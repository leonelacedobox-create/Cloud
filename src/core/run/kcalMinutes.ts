import { RUN_KCAL_KG_KM, WALK_KCAL_KG_KM, WALK_SPEED_MS } from './calories';
import type { TrackPoint } from './engine';

/**
 * Kcal por minuto de tiempo activo, con el mismo modelo que el total (correr vs caminar por velocidad del tramo).
 * Un tramo que cruza el cambio de minuto se reparte en proporción al tiempo. La suma da igual que kcalFromTrack.
 */
export function kcalPerMinute(points: readonly TrackPoint[], kg: number): number[] {
  const out: number[] = [];
  const add = (min: number, k: number) => {
    while (out.length <= min) out.push(0);
    out[min] = (out[min] ?? 0) + k;
  };
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    const dd = b.d - a.d;
    const de = b.e - a.e;
    if (dd <= 0 || de <= 0) continue;
    const speed = dd / (de / 1000);
    const kcal = kg * (dd / 1000) * (speed >= WALK_SPEED_MS ? RUN_KCAL_KG_KM : WALK_KCAL_KG_KM);
    // Repartir entre los minutos que toca el tramo.
    let t = a.e;
    while (t < b.e) {
      const min = Math.floor(t / 60_000);
      const end = Math.min(b.e, (min + 1) * 60_000);
      add(min, (kcal * (end - t)) / de);
      t = end;
    }
  }
  return out;
}

export interface KcalBar {
  /** primer minuto del grupo (0 = el primero) */
  from: number;
  mins: number;
  kcal: number;
}

/** Con más de `maxBars` minutos se agrupan de a N para que las barras se vean. */
export function groupMinutes(perMin: readonly number[], maxBars = 60): { bars: KcalBar[]; size: number } {
  const size = Math.max(1, Math.ceil(perMin.length / maxBars));
  const bars: KcalBar[] = [];
  for (let i = 0; i < perMin.length; i += size) {
    const slice = perMin.slice(i, i + size);
    bars.push({ from: i, mins: slice.length, kcal: slice.reduce((s, v) => s + v, 0) });
  }
  return { bars, size };
}

export interface KcalStats {
  total: number;
  /** promedio por minuto completo */
  avg: number;
  peakMin: number;
  peakKcal: number;
}

/** El último minuto suele ser parcial: no entra al promedio ni al pico si dura menos que eso. */
export function kcalStats(perMin: readonly number[], activeMs: number): KcalStats | null {
  if (!perMin.length) return null;
  const full = Math.max(1, Math.floor(activeMs / 60_000));
  const used = perMin.slice(0, Math.min(perMin.length, full));
  let peakMin = 0;
  used.forEach((v, i) => {
    if (v > used[peakMin]!) peakMin = i;
  });
  const total = perMin.reduce((s, v) => s + v, 0);
  return { total, avg: used.reduce((s, v) => s + v, 0) / used.length, peakMin, peakKcal: used[peakMin] ?? 0 };
}
