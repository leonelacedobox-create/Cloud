import { addDays, type DayKey } from '@/core/time/dates';

export interface Point {
  date: DayKey;
  kg: number;
}

export type Direction = 'down' | 'up' | 'flat';

export interface Trend {
  lastDelta: number | null; // vs pesaje anterior
  weekDelta: number | null; // vs pesaje de hace ~7 días (o el más viejo disponible)
  direction: Direction | null;
}

/** ±50 g se considera estable (ruido de balanza). */
const FLAT = 0.05;

export const directionOf = (d: number): Direction => (d < -FLAT ? 'down' : d > FLAT ? 'up' : 'flat');

export function trend(points: readonly Point[]): Trend {
  const n = points.length;
  if (n < 2) return { lastDelta: null, weekDelta: null, direction: null };
  const last = points[n - 1]!;
  const lastDelta = last.kg - points[n - 2]!.kg;
  const ref = addDays(last.date, -7);
  let base = points[0]!;
  for (const p of points) if (p.date <= ref) base = p;
  const weekDelta = last.kg - base.kg;
  return { lastDelta, weekDelta, direction: directionOf(lastDelta) };
}
