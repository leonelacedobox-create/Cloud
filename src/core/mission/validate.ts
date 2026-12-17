import { addDays, daysBetween, isDayKey, type DayKey } from '@/core/time/dates';

export const WEIGHT_MIN = 30;
export const WEIGHT_MAX = 350;
/** Ventana mínima: menos de 7 días no es una misión, es un capricho. */
export const MIN_MISSION_DAYS = 7;

export function validateWeight(kg: number | null): string | null {
  if (kg === null) return 'Número inválido.';
  if (kg < WEIGHT_MIN || kg > WEIGHT_MAX) return `Fuera de rango (${WEIGHT_MIN}–${WEIGHT_MAX} kg).`;
  return null;
}

export function validateTarget(current: number, target: number | null): string | null {
  const base = validateWeight(target);
  if (base) return base;
  if (target! >= current) return 'El objetivo tiene que ser MENOR que tu peso actual.';
  return null;
}

export function validateDeadline(deadline: string, today: DayKey): string | null {
  if (!isDayKey(deadline)) return 'Fecha inválida.';
  const d = daysBetween(today, deadline);
  if (d < MIN_MISSION_DAYS) return `Mínimo ${MIN_MISSION_DAYS} días desde hoy.`;
  if (d > 730) return 'Más de 2 años no es una misión. Es una excusa.';
  return null;
}

export const minDeadline = (today: DayKey) => addDays(today, MIN_MISSION_DAYS);
