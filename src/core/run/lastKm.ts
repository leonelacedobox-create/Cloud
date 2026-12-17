import type { TrackPoint } from './engine';

/**
 * Ritmo de los últimos `distM` metros (ventana móvil, tiempo activo, interpolado entre lecturas). Mide si estás
 * aflojando AHORA, cosa que el promedio de toda la carrera tapa. null mientras no hayas hecho esa distancia.
 */
export function rollingPace(points: readonly TrackPoint[], distM = 1000): number | null {
  const n = points.length;
  if (n < 2) return null;
  const last = points[n - 1]!;
  const from = last.d - distM;
  if (from < 0) return null;
  // Último punto con d <= from (búsqueda binaria: d es creciente).
  let lo = 0;
  let hi = n - 1;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if (points[mid]!.d <= from) lo = mid;
    else hi = mid - 1;
  }
  const a = points[lo]!;
  const b = points[Math.min(n - 1, lo + 1)]!;
  const f = b.d > a.d ? (from - a.d) / (b.d - a.d) : 0;
  const eAt = a.e + f * (b.e - a.e);
  const secs = (last.e - eAt) / 1000;
  return secs > 0 ? secs / (distM / 1000) : null;
}

/** Último km contra el promedio: margen de 10 s/km antes de llamarlo aflojada o aceleración. */
export const LASTKM_TOL_S = 10;
export function lastKmTrend(last: number | null, avg: number | null): 'faster' | 'even' | 'slower' | null {
  if (last === null || avg === null) return null;
  if (last > avg + LASTKM_TOL_S) return 'slower';
  if (last < avg - LASTKM_TOL_S) return 'faster';
  return 'even';
}
