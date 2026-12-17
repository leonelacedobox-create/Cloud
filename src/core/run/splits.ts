import type { TrackPoint } from './engine';

export interface Split {
  km: number; // 1, 2, 3…
  atMs: number; // tiempo activo al cruzar el km
  durationMs: number; // duración de ese km
}

/** Parciales por km, interpolando el instante exacto de cruce entre lecturas. */
export function computeSplits(points: readonly TrackPoint[], unitM = 1000): Split[] {
  const out: Split[] = [];
  let next = unitM;
  let prevAt = 0;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    while (b.d >= next && b.d > a.d) {
      const f = (next - a.d) / (b.d - a.d);
      const at = a.e + f * (b.e - a.e);
      out.push({ km: out.length + 1, atMs: at, durationMs: at - prevAt });
      prevAt = at;
      next += unitM;
    }
  }
  return out;
}
