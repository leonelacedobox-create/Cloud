import { dayKey, daysBetween, type DayKey } from '@/core/time/dates';

/** kcal aproximadas por kg de grasa corporal. */
export const KCAL_PER_KG = 7700;

export type Severity = 'moderado' | 'agresivo' | 'extremo' | 'irreal';

export interface DeficitPlan {
  kgToLose: number;
  daysLeft: number;
  weeksLeft: number;
  kgPerWeek: number;
  /** % del peso corporal por semana */
  pctPerWeek: number;
  dailyDeficitKcal: number;
  severity: Severity;
}

/**
 * Umbrales por % de peso corporal semanal (criterio relativo: 1 kg/sem no
 * pesa igual a 70 kg que a 140 kg) con techo absoluto de 2 kg/sem.
 *  ≤0.5%  moderado · ≤1%  agresivo · ≤1.5%  extremo · >1.5% o >2kg  irreal
 */
export function classify(kgPerWeek: number, currentKg: number): Severity {
  const pct = (kgPerWeek / currentKg) * 100;
  if (pct > 1.5 || kgPerWeek > 2) return 'irreal';
  if (pct > 1) return 'extremo';
  if (pct > 0.5) return 'agresivo';
  return 'moderado';
}

/** Plan de déficit desde `today` hasta el final del día límite. */
export function computePlan(currentKg: number, targetKg: number, deadline: DayKey, today: DayKey = dayKey()): DeficitPlan {
  const kgToLose = Math.max(0, currentKg - targetKg);
  // +1: el día límite cuenta completo.
  const daysLeft = Math.max(0, daysBetween(today, deadline) + 1);
  const weeksLeft = daysLeft / 7;
  const kgPerWeek = kgToLose === 0 ? 0 : daysLeft === 0 ? Infinity : kgToLose / weeksLeft;
  const pctPerWeek = currentKg > 0 ? (kgPerWeek / currentKg) * 100 : 0;
  const dailyDeficitKcal = daysLeft === 0 ? Infinity : (kgToLose * KCAL_PER_KG) / daysLeft;
  return {
    kgToLose,
    daysLeft,
    weeksLeft,
    kgPerWeek,
    pctPerWeek,
    dailyDeficitKcal,
    severity: kgToLose === 0 ? 'moderado' : classify(kgPerWeek, currentKg),
  };
}

/** Fecha límite mínima para quedar en "extremo" como máximo (1.5%/sem, ≤2kg). */
export function minRealisticDays(currentKg: number, targetKg: number): number {
  const maxPerWeek = Math.min(currentKg * 0.015, 2);
  return Math.ceil(((currentKg - targetKg) / maxPerWeek) * 7);
}

export const SEVERITY_TONE: Record<Severity, 'ok' | 'active' | 'alert'> = {
  moderado: 'ok',
  agresivo: 'active',
  extremo: 'alert',
  irreal: 'alert',
};

export const SEVERITY_TEXT: Record<Severity, string> = {
  moderado: 'Ritmo sostenible. Podés apretar más.',
  agresivo: 'Ritmo agresivo. Cero margen para excusas.',
  extremo: 'Ritmo extremo. Riesgo de perder músculo. Disciplina total.',
  irreal: 'IRREAL. Este plazo no es alcanzable sin destruirte. Corregí la fecha.',
};
