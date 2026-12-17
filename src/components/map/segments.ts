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

export interface ColoredLine {
  coords: [number, number][];
  fast: boolean;
}

export interface PacedPoint extends MapPoint {
  e: number;
  d: number;
}

/**
 * Corta la ruta en tramos coloreados: rápido (ritmo ≤ objetivo) o lento.
 * El ritmo se suaviza sobre una ventana de `win` lecturas.
 */
export function colorByPace(points: readonly PacedPoint[], targetPaceS: number, win = 3): ColoredLine[] {
  const out: ColoredLine[] = [];
  let cur: ColoredLine | null = null;
  for (let i = 1; i < points.length; i++) {
    const b = points[i]!;
    const prev = points[i - 1]!;
    if (prev.s !== b.s) {
      cur = null;
      continue;
    }
    let j = i - 1;
    while (j > 0 && i - j < win && points[j - 1]!.s === b.s) j--;
    const a = points[j]!;
    const dd = b.d - a.d;
    const pace = dd > 0 ? (b.e - a.e) / dd : Infinity; // ms/m == s/km
    const fast = pace <= targetPaceS;
    if (!cur || cur.fast !== fast) {
      cur = { coords: [[prev.lat, prev.lon]], fast };
      out.push(cur);
    }
    cur.coords.push([b.lat, b.lon]);
  }
  return out;
}
