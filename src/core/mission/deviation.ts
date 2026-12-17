import { addDays, daysBetween, type DayKey } from '@/core/time/dates';
import { KCAL_PER_KG, type DeficitPlan } from './deficit';
import { kmToBurn, ON_TRACK_KG } from './messages';

export type DeviationStatus = 'behind' | 'ahead' | 'on';

export interface DeviationReport {
  /** Gramos sobre (+) o bajo (−) la curva ideal, redondeado a 10 g. */
  grams: number;
  status: DeviationStatus;
  /** kcal equivalentes al desvío (valor absoluto). */
  kcal: number;
  /** km de carrera equivalentes al desvío (valor absoluto). */
  km: number;
  /** Gramos/día a perder desde hoy para llegar a la meta. */
  requiredGPerDay: number;
  /** Gramos/día perdidos en la última semana (null si faltan datos). */
  actualGPerDay: number | null;
}

interface Weighing {
  date: DayKey;
  kg: number;
}

/** Mínimo de días entre pesajes para medir un ritmo sin ruido de balanza. */
export const MIN_RATE_DAYS = 3;

/** Ritmo de pérdida reciente en g/día (+ = bajando). Ventana ~7 días hacia atrás desde el último pesaje. */
export function lossRate(weights: readonly Weighing[]): number | null {
  const last = weights[weights.length - 1];
  if (!last) return null;
  const ref = addDays(last.date, -7);
  let base: Weighing | undefined;
  for (const w of weights) if (w.date <= ref) base = w;
  base ??= weights[0];
  if (!base) return null;
  const days = daysBetween(base.date, last.date);
  if (days < MIN_RATE_DAYS) return null;
  return ((base.kg - last.kg) * 1000) / days;
}

export function deviationReport(devKg: number, currentKg: number, plan: DeficitPlan, weights: readonly Weighing[]): DeviationReport {
  const grams = Math.round(devKg * 100) * 10;
  const abs = Math.abs(devKg);
  const status: DeviationStatus = devKg > ON_TRACK_KG ? 'behind' : devKg < -ON_TRACK_KG ? 'ahead' : 'on';
  const requiredGPerDay = plan.daysLeft > 0 ? (plan.kgToLose * 1000) / plan.daysLeft : plan.kgToLose > 0 ? Infinity : 0;
  return {
    grams,
    status,
    kcal: abs * KCAL_PER_KG,
    km: kmToBurn(abs, currentKg),
    requiredGPerDay,
    actualGPerDay: lossRate(weights),
  };
}
