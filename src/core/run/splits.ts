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

/** Tramo final incompleto (después del último km entero). */
export function partialSplit(points: readonly { e: number; d: number }[], splits: readonly Split[], totalMs: number): { distM: number; durationMs: number } | null {
  const last = points[points.length - 1];
  if (!last) return null;
  const doneM = splits.length * 1000;
  const distM = last.d - doneM;
  if (distM < 50) return null;
  const prevAt = splits[splits.length - 1]?.atMs ?? 0;
  return { distM, durationMs: Math.max(0, totalMs - prevAt) };
}

/** Mayor cantidad de km seguidos, cada uno más rápido que el anterior (negative splits). */
export function splitStreak(splits: readonly Split[]): number {
  let best = 0;
  let cur = 0;
  for (let i = 1; i < splits.length; i++) {
    cur = splits[i]!.durationMs < splits[i - 1]!.durationMs ? cur + 1 : 0;
    best = Math.max(best, cur);
  }
  return best;
}
