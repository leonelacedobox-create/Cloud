import type { TrackPoint } from './engine';
import type { RunRecord } from './record';

/** Tiempo activo (ms) en que la ruta pasó por `d` metros (interpolado); null si nunca llegó. */
export function timeAt(points: readonly { e: number; d: number }[], d: number): number | null {
  const n = points.length;
  if (!n || d < 0 || d > points[n - 1]!.d) return null;
  let lo = 0;
  let hi = n - 1;
  while (lo < hi) {
    const mid = (lo + hi) >> 1;
    if (points[mid]!.d < d) lo = mid + 1;
    else hi = mid;
  }
  const b = points[lo]!;
  if (lo === 0 || b.d === d) return b.e;
  const a = points[lo - 1]!;
  const f = b.d > a.d ? (d - a.d) / (b.d - a.d) : 0;
  return a.e + f * (b.e - a.e);
}

/** Desde acá tiene sentido comparar (antes, el arranque y el GPS dominan). */
export const VS_MIN_M = 100;
/** Una referencia más corta que esto no sirve para comparar. */
export const VS_REF_MIN_M = 500;

export type VsLast =
  | { kind: 'race'; deltaS: number }
  | { kind: 'beyond'; extraM: number; refMs: number };

/**
 * Contra la carrera anterior a la misma distancia: deltaS < 0 = vas adelante. Pasada su distancia total, cuánto
 * más llevás y en cuánto la había terminado.
 */
export function vsLast(ref: readonly TrackPoint[], distanceM: number, elapsedMs: number): VsLast | null {
  if (distanceM < VS_MIN_M || ref.length < 2) return null;
  const last = ref[ref.length - 1]!;
  const t = timeAt(ref, distanceM);
  if (t === null) return { kind: 'beyond', extraM: distanceM - last.d, refMs: last.e };
  return { kind: 'race', deltaS: Math.round((elapsedMs - t) / 1000) };
}

/** La carrera anterior más reciente con ruta GPS de al menos 500 m (sin intervalos ni manuales). */
export function pickReference(runs: readonly RunRecord[], excludeId?: string): RunRecord | null {
  let best: RunRecord | null = null;
  for (const r of runs) {
    if (r.id === excludeId || r.source !== 'gps' || r.intervals || !r.route.length || r.distanceM < VS_REF_MIN_M) continue;
    if (!best || r.startedAt > best.startedAt) best = r;
  }
  return best;
}
