import { addDays, daysBetween, type DayKey } from '@/core/time/dates';
import { MAX_HORIZON_DAYS, STALL_KG_DAY, type Prediction } from './predict';

export const KCAL_KG = 7700;
/** kcal por km corrido (misma fórmula que las carreras). */
export const kcalPerKm = (kg: number) => kg * 1.036;

export interface ScenarioBase {
  /** peso de partida (suavizado si hay recta) */
  kg: number;
  /** kg/día medidos (negativo = bajando); 0 si no hay datos */
  slope: number;
  /** true si no hay ritmo medido */
  assumed: boolean;
}

export function scenarioBase(p: Prediction, currentKg: number): ScenarioBase {
  if (p.kind === 'eta' || p.kind === 'stalled') return { kg: p.smoothKg, slope: p.rateKgWeek / 7, assumed: false };
  return { kg: currentKg, slope: 0, assumed: true };
}

/** kcal/día extra de un escenario: comer menos + correr más km por semana. */
export const extraKcalDay = (lessKcal: number, moreKmWeek: number, kg: number) => lessKcal + (moreKmWeek * kcalPerKm(kg)) / 7;

export type ScenarioResult = { kind: 'never' } | { kind: 'eta'; days: number; date: DayKey; vsDeadline: number; slope: number };

/** Nueva fecha de llegada sumando un déficit extra al ritmo medido. */
export function scenarioEta(b: ScenarioBase, targetKg: number, deadline: DayKey, today: DayKey, extraKcal: number): ScenarioResult {
  const slope = b.slope - extraKcal / KCAL_KG;
  if (slope >= STALL_KG_DAY) return { kind: 'never' };
  const days = Math.min(MAX_HORIZON_DAYS, Math.ceil((b.kg - targetKg) / -slope - 1e-9));
  const date = addDays(today, Math.max(0, days));
  return { kind: 'eta', days, date, vsDeadline: daysBetween(deadline, date), slope };
}

/** Lo que falta para llegar justo al límite: en kcal/día de recorte o en km/semana extra (null si ya alcanza o venció). */
export function gapToDeadline(b: ScenarioBase, targetKg: number, deadline: DayKey, today: DayKey): { kcalDay: number; kmWeek: number } | null {
  const left = daysBetween(today, deadline);
  if (left <= 0 || b.kg <= targetKg) return null;
  const needSlope = -(b.kg - targetKg) / left;
  const gapKgDay = b.slope - needSlope; // > 0: falta velocidad
  if (gapKgDay <= 0) return null;
  const kcalDay = gapKgDay * KCAL_KG;
  return { kcalDay, kmWeek: (kcalDay * 7) / kcalPerKm(b.kg) };
}
