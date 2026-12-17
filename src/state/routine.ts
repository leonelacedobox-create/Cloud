import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore } from '@/core/storage/persisted';
import { buildTimeline, doneUntil, positionAt, type Step } from '@/core/training/timeline';
import type { Workout, WorkoutKind } from '@/core/training/workout';
import { WORKOUT_KINDS } from '@/core/training/workout';
import { logWorkout } from './workouts';

/**
 * Rutina guiada en curso. Se guarda en disco: si la app se cierra o recarga en medio de una rutina,
 * al volver sigue en el punto que marca el reloj (o queda pausada donde estaba).
 */
export interface RoutineSession {
  kind: WorkoutKind;
  label: string;
  steps: Step[];
  kg: number;
  startedAt: number;
  /** null = corriendo */
  pausedAt: number | null;
  pausedMs: number;
}

/** Una rutina abandonada más de 3 h se descarta al abrir. */
export const ROUTINE_STALE_MS = 3 * 3600_000;

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);

export function parseSession(d: unknown, now = Date.now()): RoutineSession | null {
  const s = d as Partial<RoutineSession> | null;
  if (!s || !s.kind || !WORKOUT_KINDS.includes(s.kind) || typeof s.label !== 'string' || !Array.isArray(s.steps)) return null;
  if (!num(s.kg) || !num(s.startedAt) || !num(s.pausedMs) || (s.pausedAt !== null && !num(s.pausedAt))) return null;
  if (now - s.startedAt > ROUTINE_STALE_MS) return null;
  const steps = s.steps.filter((x): x is Step => !!x && num((x as Step).s) && ['prep', 'work', 'rest'].includes((x as Step).kind));
  if (!steps.length) return null;
  return { kind: s.kind, label: s.label, steps, kg: s.kg, startedAt: s.startedAt, pausedAt: s.pausedAt ?? null, pausedMs: s.pausedMs };
}

export const routineStore = createPersistedStore<RoutineSession | null>({
  key: STORAGE_KEYS.activeRoutine,
  version: 1,
  initial: null,
  parse: (d) => parseSession(d),
});

export const elapsedOf = (s: RoutineSession, now: number) => Math.max(0, (s.pausedAt ?? now) - s.startedAt - s.pausedMs);

export function startRoutine(o: { kind: WorkoutKind; label: string; steps: Step[]; kg: number }, now = Date.now()) {
  routineStore.set({ ...o, startedAt: now, pausedAt: null, pausedMs: 0 });
  routineStore.flush();
}

export function togglePause(now = Date.now()) {
  const s = routineStore.get();
  if (!s) return;
  routineStore.set(s.pausedAt === null ? { ...s, pausedAt: now } : { ...s, pausedMs: s.pausedMs + (now - s.pausedAt), pausedAt: null });
  routineStore.flush();
}

/**
 * Saltea el resto del paso actual: el paso queda recortado a lo que duró de verdad, así lo salteado
 * no suma trabajo ni kcal. Un ejercicio recortado marca la rutina como incompleta.
 */
export function skipStep(now = Date.now()) {
  const s = routineStore.get();
  if (!s) return;
  const tl = buildTimeline(s.steps);
  const pos = positionAt(tl, elapsedOf(s, now));
  if (pos.finished || !pos.step) return;
  const cut: Step = { ...pos.step, s: Math.floor(pos.inMs / 100) / 10, ...(pos.step.kind === 'work' ? { cut: true } : {}) };
  routineStore.set({ ...s, steps: s.steps.map((x, i) => (i === pos.index ? cut : x)) });
}

/**
 * Cierra la rutina: guarda lo hecho (si llega al mínimo) y la saca de la pantalla.
 * Los pasos salteados ya quedaron recortados (ver skipStep).
 */
export function finishRoutine(now = Date.now()): Workout | null {
  const s = routineStore.get();
  if (!s) return null;
  const tl = buildTimeline(s.steps);
  const e = elapsedOf(s, now);
  const d = doneUntil(tl, e, s.kg);
  routineStore.set(null);
  routineStore.flush();
  return logWorkout({ kind: s.kind, label: s.label, totalS: d.totalS, workS: d.workS, kcal: d.kcal, ...(e < tl.totalMs || s.steps.some((x) => x.cut) ? { partial: true } : {}) });
}

export function cancelRoutine() {
  routineStore.set(null);
  routineStore.flush();
}
