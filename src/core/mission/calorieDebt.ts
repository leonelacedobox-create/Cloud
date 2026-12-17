import { RUN_KCAL_KG_KM } from '@/core/run/calories';

/** Ritmo de trote por defecto si todavía no hay carreras: 7:00 min/km. */
export const DEFAULT_PACE_S = 420;
/** Carreras que se promedian para el ritmo habitual. */
export const PACE_SAMPLE = 5;

export interface CalorieDebt {
  kcal: number;
  km: number;
  minutes: number;
  /** ritmo usado (s/km) */
  paceS: number;
  /** true si el ritmo sale de tus carreras, false si es el de por defecto */
  ownPace: boolean;
}

interface RunLike {
  distanceM: number;
  durationMs: number;
  startedAt: number;
}

/** Ritmo habitual (s/km): promedio ponderado por distancia de las últimas carreras de ≥1 km. */
export function usualPace(runs: readonly RunLike[], n = PACE_SAMPLE): number | null {
  const ok = runs.filter((r) => r.distanceM >= 1000 && r.durationMs > 0).sort((a, b) => b.startedAt - a.startedAt).slice(0, n);
  const m = ok.reduce((s, r) => s + r.distanceM, 0);
  if (!m) return null;
  const pace = ok.reduce((s, r) => s + r.durationMs / 1000, 0) / (m / 1000);
  // ritmos absurdos (GPS roto, caminata de 20 min/km) no sirven para mandar a correr
  return pace >= 150 && pace <= 900 ? Math.round(pace) : null;
}

/**
 * Deuda calórica: kcal excedidas → km de trote y minutos a tu ritmo para compensarlas.
 * Correr gasta ≈ 1,036 kcal por kg y km; los km se redondean hacia arriba de a 0,1 (no se regatea).
 */
export function calorieDebt(kcal: number, bodyKg: number, paceS: number | null): CalorieDebt {
  const pace = paceS ?? DEFAULT_PACE_S;
  const k = Math.max(0, Math.round(kcal));
  if (!k || !(bodyKg > 0)) return { kcal: 0, km: 0, minutes: 0, paceS: pace, ownPace: paceS !== null };
  const km = Math.ceil((k / (bodyKg * RUN_KCAL_KG_KM)) * 10) / 10;
  return { kcal: k, km, minutes: Math.ceil((km * pace) / 60), paceS: pace, ownPace: paceS !== null };
}

/** El mismo formato de ritmo que la carrera (antes había uno propio que mostraba «5:60» con 359,6 s). */
export { fmtPace } from '@/core/run/format';
