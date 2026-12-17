import type { TestKind } from '@/core/training/fitnessTest';
import { DEFAULT_FILTER, evaluateFix, type FilterConfig, type RejectReason } from '@/core/gps/filter';
import type { GeoFix } from '@/core/gps/types';
import type { Goal } from './goal';
import type { IntervalCfg } from './intervals';
import { addLap, type Lap } from './laps';

/** Punto aceptado de la ruta. */
export interface TrackPoint {
  lat: number;
  lon: number;
  t: number; // ms epoch
  e: number; // tiempo ACTIVO transcurrido al registrarlo (ms)
  d: number; // distancia acumulada (m)
  s: number; // segmento (sube tras cada pausa: no se unen tramos pausados)
  a?: number; // altitud GPS (m), si el equipo la da
}

export type RunStatus = 'idle' | 'running' | 'paused' | 'finished';

export interface RunState {
  status: RunStatus;
  startedAt: number | null;
  endedAt: number | null;
  activeMs: number; // acumulado antes del tramo actual
  resumedAt: number | null; // inicio del tramo actual (si corre)
  segment: number;
  points: TrackPoint[];
  distanceM: number;
  /** último punto aceptado del tramo actual (null tras pausa) */
  anchor: TrackPoint | null;
  rejected: Record<RejectReason, number>;
  jumpStreak: number;
  /** pausa disparada por el detector (se reanuda sola) */
  autoPaused: boolean;
  autoPauses: number;
  /** configuración elegida antes de salir */
  goal: Goal | null;
  targetPaceS: number | null;
  intervals: IntervalCfg | null;
  /** vueltas marcadas a mano */
  laps: Lap[];
  /** prueba de esfuerzo en curso (corta sola al llegar) */
  test?: TestKind;
}

export interface RunMeta {
  goal?: Goal | null;
  targetPaceS?: number | null;
  intervals?: IntervalCfg | null;
  test?: TestKind;
}

const noRejects = (): Record<RejectReason, number> => ({ accuracy: 0, stale: 0, speed: 0, jitter: 0 });

export const initialRun = (): RunState => ({
  status: 'idle',
  startedAt: null,
  endedAt: null,
  activeMs: 0,
  resumedAt: null,
  segment: 0,
  points: [],
  distanceM: 0,
  anchor: null,
  rejected: noRejects(),
  jumpStreak: 0,
  autoPaused: false,
  autoPauses: 0,
  goal: null,
  targetPaceS: null,
  intervals: null,
  laps: [],
});

export function elapsedMs(s: RunState, now: number): number {
  return s.activeMs + (s.status === 'running' && s.resumedAt !== null ? Math.max(0, now - s.resumedAt) : 0);
}

export function startRun(s: RunState, now: number, meta: RunMeta = {}): RunState {
  if (s.status !== 'idle') return s;
  return { ...initialRun(), status: 'running', startedAt: now, resumedAt: now, goal: meta.goal ?? null, targetPaceS: meta.targetPaceS ?? null, intervals: meta.intervals ?? null, ...(meta.test ? { test: meta.test } : {}) };
}

/** `auto`: pausa del detector. Una pausa manual sobre una auto la vuelve manual. */
export function pauseRun(s: RunState, now: number, auto = false): RunState {
  if (s.status === 'paused' && s.autoPaused && !auto) return { ...s, autoPaused: false };
  if (s.status !== 'running') return s;
  const at = s.resumedAt !== null ? Math.max(now, s.resumedAt) : now;
  return {
    ...s,
    status: 'paused',
    activeMs: elapsedMs(s, at),
    resumedAt: null,
    anchor: null,
    autoPaused: auto,
    autoPauses: s.autoPauses + (auto ? 1 : 0),
  };
}

export function resumeRun(s: RunState, now: number): RunState {
  if (s.status !== 'paused') return s;
  return { ...s, status: 'running', resumedAt: now, segment: s.segment + 1, anchor: null, autoPaused: false };
}

export function finishRun(s: RunState, now: number): RunState {
  if (s.status !== 'running' && s.status !== 'paused') return s;
  return { ...s, status: 'finished', activeMs: elapsedMs(s, now), resumedAt: null, endedAt: now, anchor: null, autoPaused: false };
}

/** Procesa una lectura cruda mientras se corre: filtra y, si entra, suma a la ruta. */
export function addFix(s: RunState, f: GeoFix, cfg: FilterConfig = DEFAULT_FILTER): RunState {
  if (s.status !== 'running' || s.resumedAt === null) return s;
  const v = evaluateFix(s.anchor, f, cfg);
  let step = v.stepM;
  if (!v.accept) {
    const jumpStreak = v.reason === 'speed' ? s.jumpStreak + 1 : s.jumpStreak;
    const rejected = { ...s.rejected, [v.reason]: s.rejected[v.reason] + 1 };
    // Saltos consecutivos: el ancla era el punto malo. Re-anclar sin sumar distancia.
    if (v.reason !== 'speed' || jumpStreak < cfg.reanchorAfter) return { ...s, rejected, jumpStreak };
    step = 0;
  }
  const e = s.activeMs + Math.max(0, f.t - s.resumedAt);
  const d = s.distanceM + step;
  const pt: TrackPoint = { lat: f.lat, lon: f.lon, t: f.t, e, d, s: s.segment };
  if (f.alt !== null && Number.isFinite(f.alt)) pt.a = f.alt;
  return { ...s, points: [...s.points, pt], distanceM: d, anchor: pt, jumpStreak: 0 };
}

/** Marca una vuelta con el tiempo activo y la distancia de ahora (sólo corriendo). */
export function markLap(s: RunState, now: number): RunState {
  if (s.status !== 'running') return s;
  const laps = addLap(s.laps, elapsedMs(s, now), s.distanceM);
  return laps === s.laps ? s : { ...s, laps };
}

/** Ritmo promedio (seg/km). */
export function avgPace(distanceM: number, elapsed: number): number | null {
  return distanceM >= 50 ? elapsed / 1000 / (distanceM / 1000) : null;
}

/** Ritmo actual (seg/km) sobre la ventana final de `windowMs` de tiempo activo. */
export function currentPace(points: readonly TrackPoint[], windowMs = 30_000): number | null {
  const n = points.length;
  if (n < 2) return null;
  const last = points[n - 1]!;
  let i = n - 2;
  while (i > 0 && last.e - points[i]!.e < windowMs) i--;
  const first = points[i]!;
  const dd = last.d - first.d;
  const de = last.e - first.e;
  if (dd < 15 || de <= 0) return null;
  return de / 1000 / (dd / 1000);
}
