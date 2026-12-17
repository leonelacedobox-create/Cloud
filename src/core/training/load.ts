import type { RunRecord } from '@/core/run/record';
import { strengthDay, type StrengthSet } from '@/core/strength/strength';
import { addDays, type DayKey } from '@/core/time/dates';
import type { Workout, WorkoutKind } from './workout';

/**
 * Carga de entrenamiento (unidades arbitrarias ≈ minutos × intensidad 1–10, al estilo sRPE).
 * La relación aguda/crónica (7 días contra el promedio semanal de 28) marca saltos bruscos:
 * por encima de 1,5 el riesgo de lesión sube fuerte.
 */
export interface LoadSources {
  runs: readonly RunRecord[];
  strength: readonly StrengthSet[];
  workouts: readonly Workout[];
}

export const KIND_INTENSITY: Record<WorkoutKind, number> = { express: 7, hiit: 8, test: 9, warmup: 3, cooldown: 2, activeRest: 2 };
/** Fuerza: el tiempo bajo tensión es una fracción de la sesión real (pausas incluidas). */
export const STRENGTH_SESSION_X = 2;
export const STRENGTH_INTENSITY = 5;

/** Intensidad de una carrera por su velocidad media (o 8 si fueron intervalos). */
export function runIntensity(r: RunRecord): number {
  if (r.intervals) return 8;
  const v = r.durationMs > 0 ? r.distanceM / ((r.movingMs ?? r.durationMs) / 1000) : 0;
  return v >= 3.3 ? 8 : v >= 2.7 ? 7 : v >= 2 ? 6 : 4;
}

export function dayLoad(day: DayKey, s: LoadSources): number {
  let load = 0;
  for (const r of s.runs) if (r.date === day) load += ((r.movingMs ?? r.durationMs) / 60_000) * runIntensity(r);
  load += strengthDay(s.strength, day).minutes * STRENGTH_SESSION_X * STRENGTH_INTENSITY;
  for (const w of s.workouts) if (w.date === day) load += (w.totalS / 60) * KIND_INTENSITY[w.kind];
  return Math.round(load);
}

/** Carga diaria de los últimos `n` días, el más viejo primero (hoy incluido). */
export const loadSeries = (s: LoadSources, today: DayKey, n = 28): number[] => Array.from({ length: n }, (_, i) => dayLoad(addDays(today, i - n + 1), s));

export type LoadLevel = 'building' | 'low' | 'ok' | 'caution' | 'overload';

export const RATIO = { low: 0.8, caution: 1.3, overload: 1.5 } as const;
/** Con menos de esto por semana no hay base para comparar. */
export const MIN_CHRONIC = 150;
/** Días seguidos con carga que piden un descanso. */
export const NO_REST_DAYS = 7;
/** Un día con menos carga que esto cuenta como descanso (estirar, caminar un rato). */
export const REST_DAY_MAX = 40;

export interface LoadStatus {
  acute: number;
  /** promedio semanal de las últimas 4 semanas */
  chronic: number;
  ratio: number | null;
  level: LoadLevel;
  /** días seguidos con carga de verdad, terminando hoy (o ayer si hoy todavía no hubo nada) */
  streak: number;
  noRest: boolean;
}

export function loadStatus(series28: readonly number[]): LoadStatus {
  const acute = series28.slice(-7).reduce((a, b) => a + b, 0);
  const chronic = series28.reduce((a, b) => a + b, 0) / 4;
  const ratio = chronic > 0 ? Math.round((acute / chronic) * 100) / 100 : null;
  const level: LoadLevel =
    chronic < MIN_CHRONIC || ratio === null ? 'building' : ratio > RATIO.overload ? 'overload' : ratio > RATIO.caution ? 'caution' : ratio < RATIO.low ? 'low' : 'ok';
  const days = [...series28];
  if ((days.at(-1) ?? 0) <= REST_DAY_MAX) days.pop(); // hoy sin carga todavía no cuenta ni corta
  let streak = 0;
  for (let i = days.length - 1; i >= 0 && (days[i] ?? 0) > REST_DAY_MAX; i--) streak++;
  return { acute, chronic: Math.round(chronic), ratio, level, streak, noRest: streak >= NO_REST_DAYS };
}

export const LEVEL_TEXT: Record<LoadLevel, string> = {
  building: 'Juntando base: todavía no hay 4 semanas para comparar.',
  low: 'Carga por debajo de tu promedio: estás aflojando.',
  ok: 'Zona óptima: carga sostenible.',
  caution: 'Subiste rápido: cuidá la próxima semana.',
  overload: 'Sobrecarga: riesgo de lesión. Bajá la intensidad o tomá descanso activo.',
};
