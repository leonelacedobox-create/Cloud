import { decode, encode } from '@/core/gps/polyline';
import type { RunState, TrackPoint } from './engine';
import { isGoal } from './goal';
import { isIntervalCfg } from './intervals';

/**
 * Puntos en polyline delta: lat/lon a 0,1 m, t y e en ms (t relativo al inicio: el codificador usa enteros de
 * 32 bits), d en dm, tramo. ~13 caracteres por punto contra ~110 en JSON: 2 h de GPS pasan de 1,2 MB a ~150 KB.
 */
const PT_FACTORS = [1e6, 1e6, 1, 1, 10, 1] as const;

export const packPoints = (points: readonly TrackPoint[], t0: number) => encode(points.map((p) => [p.lat, p.lon, p.t - t0, p.e, p.d, p.s]), PT_FACTORS);

export const unpackPoints = (str: string, t0: number): TrackPoint[] =>
  decode(str, PT_FACTORS).map(([lat, lon, t, e, d, s]) => ({ lat: lat!, lon: lon!, t: t! + t0, e: e!, d: d!, s: s! }));

/**
 * Serialización de la carrera EN CURSO para sobrevivir a que el sistema mate
 * la pestaña (iOS lo hace con la pantalla apagada). Al recuperar queda en PAUSA.
 */
export function serializeActive(s: RunState, savedAt: number): string {
  return JSON.stringify({ ...s, points: undefined, pts: packPoints(s.points, s.startedAt ?? 0), anchor: null, savedAt });
}

/** Formato compacto (`pts`) o el viejo (`points` en JSON) de una versión anterior. */
function restorePoints(r: Record<string, unknown>, t0: number): TrackPoint[] | null {
  if (typeof r.pts === 'string') return unpackPoints(r.pts, t0);
  return Array.isArray(r.points) ? r.points.filter(isPoint) : null;
}

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);

function isPoint(p: unknown): p is TrackPoint {
  const r = p as Partial<TrackPoint> | null;
  return !!r && num(r.lat) && num(r.lon) && num(r.t) && num(r.e) && num(r.d) && num(r.s);
}

export function restoreActive(raw: string | null, now: number): RunState | null {
  if (!raw) return null;
  try {
    const r = JSON.parse(raw) as Record<string, unknown>;
    if (r.status !== 'running' && r.status !== 'paused') return null;
    if (!num(r.startedAt) || !num(r.activeMs) || !num(r.distanceM)) return null;
    // Más de 12 h sin tocar: no es una carrera, es basura.
    if (num(r.savedAt) && now - r.savedAt > 12 * 3600_000) return null;
    const points = restorePoints(r, r.startedAt);
    if (!points) return null;
    // Si corría, el tiempo activo se corta en el último guardado (no se inventa tiempo).
    const activeMs = r.status === 'running' && num(r.resumedAt) && num(r.savedAt) ? r.activeMs + Math.max(0, r.savedAt - r.resumedAt) : r.activeMs;
    const rej = (r.rejected ?? {}) as Record<string, unknown>;
    return {
      status: 'paused',
      startedAt: r.startedAt,
      endedAt: null,
      activeMs,
      resumedAt: null,
      segment: num(r.segment) ? r.segment : 0,
      points,
      distanceM: r.distanceM,
      anchor: null,
      rejected: { accuracy: num(rej.accuracy) ? rej.accuracy : 0, stale: num(rej.stale) ? rej.stale : 0, speed: num(rej.speed) ? rej.speed : 0, jitter: num(rej.jitter) ? rej.jitter : 0 },
      jumpStreak: 0,
      autoPaused: false,
      autoPauses: num(r.autoPauses) ? r.autoPauses : 0,
      goal: isGoal(r.goal) ? r.goal : null,
      targetPaceS: num(r.targetPaceS) ? r.targetPaceS : null,
      intervals: isIntervalCfg(r.intervals) ? r.intervals : null,
    };
  } catch {
    return null;
  }
}

/** % de lecturas útiles (aceptadas + ruido estático) sobre el total recibido mientras corría. */
export function gpsQuality(s: RunState): number | null {
  const bad = s.rejected.accuracy + s.rejected.speed + s.rejected.stale;
  const total = s.points.length + s.rejected.jitter + bad;
  return total >= 10 ? ((total - bad) / total) * 100 : null;
}
