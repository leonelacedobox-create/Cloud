import type { TrackPoint } from './engine';

/**
 * Desnivel acumulado. La altitud del GPS es MALA (±10–20 m de ruido): sumar cada subida inflaría 300 m en una
 * vuelta plana. Dos defensas: mediana móvil de 5 lecturas (mata picos sueltos) e histéresis de ELEV_HYST_M (sólo
 * cuenta una subida cuando el terreno ya subió eso desde el último punto de referencia).
 */
export const ELEV_HYST_M = 4;
/** Lecturas con altitud que hacen falta para dar un número. */
export const ELEV_MIN_POINTS = 10;
/** Proporción mínima de lecturas con altitud (sin esto el número miente). */
export const ELEV_MIN_COVERAGE = 0.5;

export interface Elevation {
  gainM: number;
  lossM: number;
  minM: number;
  maxM: number;
}

function median5(xs: readonly number[], i: number): number {
  const w = xs.slice(Math.max(0, i - 2), i + 3).sort((a, b) => a - b);
  return w[Math.floor(w.length / 2)]!;
}

export function elevation(points: readonly TrackPoint[]): Elevation | null {
  const withAlt = points.filter((p): p is TrackPoint & { a: number } => typeof p.a === 'number' && Number.isFinite(p.a));
  if (withAlt.length < ELEV_MIN_POINTS || withAlt.length < points.length * ELEV_MIN_COVERAGE) return null;
  let gain = 0;
  let loss = 0;
  let min = Infinity;
  let max = -Infinity;
  // Por tramo: lo que pasa en una pausa no se corrió.
  const segs = new Map<number, number[]>();
  for (const p of withAlt) {
    const arr = segs.get(p.s);
    if (arr) arr.push(p.a);
    else segs.set(p.s, [p.a]);
  }
  for (const raw of segs.values()) {
    const xs = raw.map((_, i) => median5(raw, i));
    let ref = xs[0]!;
    for (const a of xs) {
      min = Math.min(min, a);
      max = Math.max(max, a);
      if (a - ref >= ELEV_HYST_M) {
        gain += a - ref;
        ref = a;
      } else if (ref - a >= ELEV_HYST_M) {
        loss += ref - a;
        ref = a;
      }
    }
  }
  return { gainM: Math.round(gain), lossM: Math.round(loss), minM: Math.round(min), maxM: Math.round(max) };
}

