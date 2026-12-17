import { onDate } from '@/core/time/byDate';
import { isDayKey, type DayKey } from '@/core/time/dates';

/** Tipo de sesión complementaria (no carrera, no series de fuerza sueltas). */
export type WorkoutKind = 'express' | 'hiit' | 'warmup' | 'cooldown' | 'activeRest' | 'test';

export const WORKOUT_KINDS: readonly WorkoutKind[] = ['express', 'hiit', 'warmup', 'cooldown', 'activeRest', 'test'];

export const KIND_LABEL: Record<WorkoutKind, string> = {
  express: 'Rutina express',
  hiit: 'HIIT',
  warmup: 'Calentamiento',
  cooldown: 'Enfriamiento',
  activeRest: 'Descanso activo',
  test: 'Prueba de esfuerzo',
};

export interface Workout {
  id: string;
  date: DayKey;
  ts: number;
  kind: WorkoutKind;
  /** nombre de la rutina o preset («Quema 10», «Tabata») */
  label: string;
  /** duración total en segundos (trabajo + pausas) */
  totalS: number;
  /** segundos de trabajo */
  workS: number;
  kcal: number;
  /** se cortó antes del final */
  partial?: boolean;
}

/** Minutos de sesión complementaria que cuentan como día entrenado (calentar y enfriar no cuentan). */
export const WORKOUT_MIN_MIN = 10;
/** Por debajo de esto no se guarda: arrancar y cortar no es entrenar. */
export const WORKOUT_SAVE_MIN_S = 60;

export const countsAsTraining = (k: WorkoutKind) => k === 'express' || k === 'hiit' || k === 'test';

export interface WorkoutDay {
  n: number;
  kcal: number;
  /** minutos totales de sesiones que cuentan como entrenamiento */
  trainMin: number;
  /** minutos totales de todo (incluye calentar, enfriar y descanso activo) */
  allMin: number;
}

export function workoutDay(list: readonly Workout[], day: DayKey): WorkoutDay {
  let n = 0;
  let kcal = 0;
  let train = 0;
  let all = 0;
  for (const w of onDate(list, day)) {
    n++;
    kcal += w.kcal;
    all += w.totalS;
    if (countsAsTraining(w.kind)) train += w.totalS;
  }
  return { n, kcal, trainMin: train / 60, allMin: all / 60 };
}

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);

export function parseWorkout(v: unknown): Workout | null {
  const w = v as Partial<Workout> | null;
  if (!w || typeof w.id !== 'string' || !isDayKey(w.date) || !num(w.ts)) return null;
  if (!w.kind || !WORKOUT_KINDS.includes(w.kind) || !num(w.totalS) || !num(w.workS) || !num(w.kcal)) return null;
  if (w.totalS < 0 || w.totalS > 6 * 3600 || w.workS < 0 || w.workS > w.totalS || w.kcal < 0 || w.kcal > 5000) return null;
  const out: Workout = { id: w.id, date: w.date, ts: w.ts, kind: w.kind, label: typeof w.label === 'string' ? w.label.slice(0, 40) : KIND_LABEL[w.kind], totalS: w.totalS, workS: w.workS, kcal: w.kcal };
  if (w.partial === true) out.partial = true;
  return out;
}
