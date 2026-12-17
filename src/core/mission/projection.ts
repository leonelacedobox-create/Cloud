import { addDays, daysBetween, type DayKey } from '@/core/time/dates';

/** Ventana para medir el ritmo de la proyección: 14 días (más estable que la semana del predictor). */
export const PROJ_WINDOW = 14;
export const PROJ_MIN_POINTS = 3;
export const PROJ_MIN_SPAN = 5;
export const HORIZONS = [30, 60, 90] as const;

export interface ProjectionRow {
  days: number;
  day: DayKey;
  /** peso al ritmo actual */
  actualKg: number;
  /** peso que exige el plan ese día */
  requiredKg: number;
  /** actual − exigido (+ = atrasado) */
  gapKg: number;
  /** al ritmo actual ya llegó a la meta */
  reached: boolean;
}

export type Projection =
  | { kind: 'insufficient'; points: number; span: number }
  | { kind: 'ok'; rateKgWeek: number; requiredKgWeek: number; smoothKg: number; rows: ProjectionRow[] };

interface Weighing {
  date: DayKey;
  kg: number;
}

const r2 = (v: number) => Math.round(v * 100) / 100;

/**
 * Proyección a 30, 60 y 90 días: recta de los pesajes de las últimas 2 semanas contra lo que exige el plan
 * (bajar desde hoy hasta la meta en los días que quedan). Pasada la fecha límite el exigido es la meta.
 */
export function projection(weights: readonly Weighing[], targetKg: number, deadline: DayKey, today: DayKey): Projection {
  const from = addDays(today, -PROJ_WINDOW);
  const win = weights.filter((w) => w.date >= from && w.date <= today);
  const dates = win.map((w) => w.date).sort();
  const span = dates.length ? daysBetween(dates[0]!, dates[dates.length - 1]!) : 0;
  if (win.length < PROJ_MIN_POINTS || span < PROJ_MIN_SPAN) return { kind: 'insufficient', points: win.length, span };

  const pts = win.map((w) => ({ x: daysBetween(from, w.date), y: w.kg }));
  const mx = pts.reduce((s, p) => s + p.x, 0) / pts.length;
  const my = pts.reduce((s, p) => s + p.y, 0) / pts.length;
  let sxx = 0;
  let sxy = 0;
  for (const p of pts) {
    sxx += (p.x - mx) ** 2;
    sxy += (p.x - mx) * (p.y - my);
  }
  const b = sxx ? sxy / sxx : 0;
  const smoothKg = my + b * (PROJ_WINDOW - mx);
  const left = Math.max(0, daysBetween(today, deadline));
  const toLose = Math.max(0, smoothKg - targetKg);
  const reqPerDay = left > 0 ? toLose / left : toLose;
  const rows = HORIZONS.map((h) => {
    const actual = Math.max(targetKg - 20, smoothKg + b * h);
    const required = Math.max(targetKg, smoothKg - reqPerDay * Math.min(h, left || h));
    return { days: h, day: addDays(today, h), actualKg: r2(actual), requiredKg: r2(required), gapKg: r2(actual - required), reached: actual <= targetKg };
  });
  return { kind: 'ok', rateKgWeek: r2(b * 7), requiredKgWeek: r2(-reqPerDay * 7), smoothKg: r2(smoothKg), rows };
}
