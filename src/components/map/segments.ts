import type { LatLon } from '@/core/gps/geo';

export interface MapPoint extends LatLon {
  s: number; // segmento
}

/** Agrupa puntos por tramo (no se dibujan líneas a través de pausas). */
export function segmentsOf(points: readonly MapPoint[]): [number, number][][] {
  const out: [number, number][][] = [];
  let cur: [number, number][] = [];
  let seg: number | null = null;
  for (const p of points) {
    if (seg !== null && p.s !== seg) {
      if (cur.length) out.push(cur);
      cur = [];
    }
    seg = p.s;
    cur.push([p.lat, p.lon]);
  }
  if (cur.length) out.push(cur);
  return out;
}
