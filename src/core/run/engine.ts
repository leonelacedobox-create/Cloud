import { haversine } from '@/core/gps/geo';
import type { GeoFix } from '@/core/gps/types';

/** Punto aceptado de la ruta. */
export interface TrackPoint {
  lat: number;
  lon: number;
  t: number; // ms epoch
  e: number; // tiempo ACTIVO transcurrido al registrarlo (ms)
  d: number; // distancia acumulada (m)
  s: number; // segmento (sube tras cada pausa: no se unen tramos pausados)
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
}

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
});

export function elapsedMs(s: RunState, now: number): number {
  return s.activeMs + (s.status === 'running' && s.resumedAt !== null ? Math.max(0, now - s.resumedAt) : 0);
}

export function startRun(s: RunState, now: number): RunState {
  if (s.status !== 'idle') return s;
  return { ...initialRun(), status: 'running', startedAt: now, resumedAt: now };
}

export function pauseRun(s: RunState, now: number): RunState {
  if (s.status !== 'running') return s;
  return { ...s, status: 'paused', activeMs: elapsedMs(s, now), resumedAt: null, anchor: null };
}

export function resumeRun(s: RunState, now: number): RunState {
  if (s.status !== 'paused') return s;
  return { ...s, status: 'running', resumedAt: now, segment: s.segment + 1, anchor: null };
}

export function finishRun(s: RunState, now: number): RunState {
  if (s.status !== 'running' && s.status !== 'paused') return s;
  return { ...s, status: 'finished', activeMs: elapsedMs(s, now), resumedAt: null, endedAt: now, anchor: null };
}

/** Agrega una lectura (ya filtrada) mientras se corre. */
export function addFix(s: RunState, f: GeoFix): RunState {
  if (s.status !== 'running' || s.resumedAt === null) return s;
  const e = s.activeMs + Math.max(0, f.t - s.resumedAt);
  const step = s.anchor ? haversine(s.anchor, f) : 0;
  const d = s.distanceM + step;
  const pt: TrackPoint = { lat: f.lat, lon: f.lon, t: f.t, e, d, s: s.segment };
  return { ...s, points: [...s.points, pt], distanceM: d, anchor: pt };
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
