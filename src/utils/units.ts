import type { WeightUnit } from '../types/gym';

const LB_PER_KG = 2.2046226218;

/** kg guardados → número que ve el usuario. */
export function fromKg(kg: number, unit: WeightUnit): number {
  // En libras se redondea a 0,5: ninguna máquina usa un paso menor.
  return unit === 'lb' ? Math.round(kg * LB_PER_KG * 2) / 2 : Math.round(kg * 100) / 100;
}

/** Número escrito por el usuario → kg. */
export const toKg = (value: number, unit: WeightUnit): number =>
  unit === 'lb' ? value / LB_PER_KG : value;

export const formatNumber = (value: number): string =>
  value.toLocaleString('es', { maximumFractionDigits: 2 });

export const formatWeight = (kg: number, unit: WeightUnit): string =>
  kg > 0 ? `${formatNumber(fromKg(kg, unit))} ${unit}` : 'Sin peso';

export const weightStep = (unit: WeightUnit): number => (unit === 'lb' ? 5 : 2.5);
