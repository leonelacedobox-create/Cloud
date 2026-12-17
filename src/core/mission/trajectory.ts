import { endOfDay, type DayKey } from '@/core/time/dates';

export interface TrajectoryInput {
  startWeight: number;
  targetWeight: number;
  startDate: string; // ISO
  deadline: DayKey;
}

/** Peso ideal en el instante t: recta desde el inicio hasta el objetivo al final del día límite. */
export function idealWeightAt(p: TrajectoryInput, t: Date): number {
  const t0 = new Date(p.startDate).getTime();
  const t1 = endOfDay(p.deadline).getTime();
  if (t1 <= t0) return p.targetWeight;
  const f = Math.min(1, Math.max(0, (t.getTime() - t0) / (t1 - t0)));
  return p.startWeight + (p.targetWeight - p.startWeight) * f;
}

/** kg por encima (+) o por debajo (−) de la curva ideal. */
export function deviationKg(p: TrajectoryInput, currentKg: number, t: Date): number {
  return currentKg - idealWeightAt(p, t);
}
