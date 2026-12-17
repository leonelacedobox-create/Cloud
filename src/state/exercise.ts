import type { DayKey } from '@/core/time/dates';

/**
 * kcal de entrenamiento del día. Punto único de integración: las carreras
 * (0.0.33) y la fuerza (0.0.46) se suman acá.
 */
export function burnedOn(_day: DayKey): number {
  return 0;
}
