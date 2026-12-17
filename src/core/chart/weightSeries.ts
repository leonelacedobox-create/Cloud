import { idealWeightAt, type TrajectoryInput } from '@/core/mission/trajectory';
import { addDays, dayKey, daysBetween, parseDayKey, type DayKey } from '@/core/time/dates';

export type ChartRange = 'mission' | 'recent';
export const RECENT_DAYS = 30;

export interface SeriesPoint {
  day: DayKey;
  i: number; // días desde el inicio de la ventana
  kg: number;
}

export interface WeightSeries {
  from: DayKey;
  to: DayKey;
  span: number; // días de la ventana (≥ 1)
  real: SeriesPoint[];
  ideal: SeriesPoint[]; // tramos rectos: bastan los quiebres
  target: number;
  showTarget: boolean;
  todayI: number | null; // null si hoy está en el borde derecho
  yMin: number;
  yMax: number;
}

interface Weighing {
  date: DayKey;
  kg: number;
}

/** Peso ideal para un día de calendario (mediodía local, coherente con la recta de la misión). */
export function idealOn(p: TrajectoryInput, day: DayKey): number {
  if (day >= p.deadline) return p.targetWeight;
  const t = parseDayKey(day);
  t.setHours(12);
  return idealWeightAt(p, t);
}

/**
 * Serie del gráfico de peso.
 * - mission: inicio → fecha límite (o hoy si ya venció).
 * - recent: últimos 30 días hasta hoy.
 */
export function weightSeries(
  p: TrajectoryInput,
  weights: readonly Weighing[],
  range: ChartRange,
  today: DayKey = dayKey(),
): WeightSeries {
  const start = dayKey(new Date(p.startDate));
  const lastW = weights[weights.length - 1]?.date ?? today;
  const latest = lastW > today ? lastW : today;
  let from: DayKey;
  let to: DayKey;
  if (range === 'mission') {
    from = start;
    to = p.deadline > latest ? p.deadline : latest;
  } else {
    to = latest;
    const back = addDays(to, -(RECENT_DAYS - 1));
    from = back > start ? back : start;
    if (from > to) from = to;
  }
  const span = Math.max(1, daysBetween(from, to));
  const at = (day: DayKey) => daysBetween(from, day);

  const real = weights.filter((w) => w.date >= from && w.date <= to).map((w) => ({ day: w.date, i: at(w.date), kg: w.kg }));

  const breaks = [from, to];
  if (p.deadline > from && p.deadline < to) breaks.splice(1, 0, p.deadline);
  const ideal = breaks.map((day) => ({ day, i: at(day), kg: idealOn(p, day) }));

  const vals = [...real.map((r) => r.kg), ...ideal.map((r) => r.kg)];
  let lo = Math.min(...vals);
  let hi = Math.max(...vals);
  const showTarget = range === 'mission' || (p.targetWeight >= lo - 1 && p.targetWeight <= hi + 1);
  if (showTarget) {
    lo = Math.min(lo, p.targetWeight);
    hi = Math.max(hi, p.targetWeight);
  }
  // Margen: 8 % del rango, mínimo 0.3 kg; amplitud total mínima 2 kg.
  const pad = Math.max(0.3, (hi - lo) * 0.08);
  lo -= pad;
  hi += pad;
  if (hi - lo < 2) {
    const mid = (hi + lo) / 2;
    lo = mid - 1;
    hi = mid + 1;
  }
  const todayI = today < to && today >= from ? at(today) : null;
  return { from, to, span, real, ideal, target: p.targetWeight, showTarget, todayI, yMin: lo, yMax: hi };
}

/** kg sobre (+) / bajo (−) la recta ideal en el día de cada pesaje. */
export const deviationOn = (p: TrajectoryInput, pt: { day: DayKey; kg: number }): number => pt.kg - idealOn(p, pt.day);

export interface Forecast {
  /** dos puntos: hoy (peso suavizado) → llegada o borde derecho */
  points: [SeriesPoint, SeriesPoint];
  /** llega a la meta dentro de la ventana */
  arrives: boolean;
}

/**
 * Proyección del ritmo de 7 días sobre la ventana del gráfico (sólo si hoy está adentro).
 * Si la llegada cae después del borde, la línea termina en el borde con el peso que tendrías ahí.
 */
export function forecastOf(s: WeightSeries, today: DayKey, smoothKg: number, slopeKgDay: number, arrival: DayKey): Forecast | null {
  if (s.todayI === null || slopeKgDay >= 0) return null;
  const a: SeriesPoint = { day: today, i: s.todayI, kg: smoothKg };
  if (arrival <= s.to) return { points: [a, { day: arrival, i: daysBetween(s.from, arrival), kg: s.target }], arrives: true };
  const days = daysBetween(today, s.to);
  return { points: [a, { day: s.to, i: s.span, kg: smoothKg + slopeKgDay * days }], arrives: false };
}
