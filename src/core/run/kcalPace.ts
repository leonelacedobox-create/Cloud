import { RUN_KCAL_KG_KM, WALK_KCAL_KG_KM, WALK_SPEED_MS } from './calories';

/** Más rápido que esto no es un plan, es una fantasía. */
export const FASTEST_PACE_S = 180;
/** Ritmo desde el que se cuenta como caminata (8:20/km = 2 m/s). */
export const WALK_PACE_S = Math.round(1000 / WALK_SPEED_MS);

export type KcalPlan =
  | { mode: 'run'; km: number; paceS: number }
  /** el tiempo sobra: trotando suave (8:20) se cumple antes */
  | { mode: 'easy'; km: number; paceS: number; minutes: number }
  | { mode: 'impossible'; km: number; minMinutes: number };

/**
 * Ritmo necesario para quemar `kcal` en `minutes`: correr gasta ≈1,036 kcal por kg y km sin importar el ritmo, así
 * que la distancia es fija y el tiempo define el ritmo. Más lento que 8:20 ya es caminar (rinde la mitad).
 */
export function kcalPlan(kcal: number, kg: number, minutes: number): KcalPlan | null {
  if (!(kcal > 0) || !(kg > 0) || !(minutes > 0)) return null;
  const km = kcal / (kg * RUN_KCAL_KG_KM);
  const paceS = (minutes * 60) / km;
  if (paceS < FASTEST_PACE_S) return { mode: 'impossible', km, minMinutes: Math.ceil((km * FASTEST_PACE_S) / 60) };
  if (paceS > WALK_PACE_S) return { mode: 'easy', km, paceS: WALK_PACE_S, minutes: Math.ceil((km * WALK_PACE_S) / 60) };
  return { mode: 'run', km, paceS };
}

/** Caminando en vez de correr: cuántos km y minutos hacen falta (a 6 km/h). */
export function walkAlternative(kcal: number, kg: number): { km: number; minutes: number } | null {
  if (!(kcal > 0) || !(kg > 0)) return null;
  const km = kcal / (kg * WALK_KCAL_KG_KM);
  return { km, minutes: Math.ceil(km * 10) };
}
