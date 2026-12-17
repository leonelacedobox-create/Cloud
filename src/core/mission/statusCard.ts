import { lossRate } from './deviation';

export interface StatusSummary {
  currentKg: number;
  /** cambio contra el pesaje anterior */
  lastDelta: number | null;
  leftKg: number;
  /** % del total ya bajado (0–100) */
  donePct: number;
  /** kg por semana que exige el plan desde hoy (positivo = bajar) */
  requiredKgWeek: number;
  /** kg por semana reales (últimos ~7 días, positivo = bajando), null si faltan datos */
  actualKgWeek: number | null;
  /** el ritmo exigido es agresivo (más de 1 kg/semana) */
  aggressive: boolean;
}

/** Ritmo exigido por encima del cual el plan es agresivo. */
export const AGGRESSIVE_KG_WEEK = 1;

interface Point {
  date: string;
  kg: number;
}

const r2 = (v: number) => Math.round(v * 100) / 100;

/** Tarjeta de estado: peso actual, lo que falta y el ritmo semanal exigido contra el real. */
export function statusSummary(weights: readonly Point[], startKg: number, targetKg: number, currentKg: number, daysLeft: number): StatusSummary {
  const n = weights.length;
  const lastDelta = n >= 2 ? r2(weights[n - 1]!.kg - weights[n - 2]!.kg) : null;
  const leftKg = r2(Math.max(0, currentKg - targetKg));
  const total = startKg - targetKg;
  const donePct = total > 0 ? Math.round(Math.min(100, Math.max(0, ((startKg - currentKg) / total) * 100))) : 100;
  const requiredKgWeek = leftKg === 0 ? 0 : daysLeft > 0 ? r2((leftKg / daysLeft) * 7) : Infinity;
  const g = lossRate(weights);
  return { currentKg, lastDelta, leftKg, donePct, requiredKgWeek, actualKgWeek: g === null ? null : r2((g * 7) / 1000), aggressive: requiredKgWeek > AGGRESSIVE_KG_WEEK };
}
