import { addDays, type DayKey } from '@/core/time/dates';
import type { Exercise, StrengthSet } from './strength';

export type RetoMode = 'pushups' | 'squats' | 'both';
export const RETO_MODES: readonly RetoMode[] = ['pushups', 'squats', 'both'];
export const isRetoMode = (v: unknown): v is RetoMode => RETO_MODES.includes(v as RetoMode);
export const RETO_TARGET = 100;
/** Ventana del día en la que se reparte el reto (para el «deberías llevar»). */
export const RETO_FROM_H = 8;
export const RETO_TO_H = 22;

export const retoExercises = (m: RetoMode): Exercise[] => (m === 'both' ? ['pushups', 'squats'] : [m]);

export function retoReps(sets: readonly StrengthSet[], day: DayKey): Record<'pushups' | 'squats', number> {
  const out = { pushups: 0, squats: 0 };
  for (const s of sets) if (s.date === day && (s.ex === 'pushups' || s.ex === 'squats')) out[s.ex] += s.amount;
  return out;
}

export const retoDone = (sets: readonly StrengthSet[], day: DayKey, m: RetoMode) => {
  const r = retoReps(sets, day);
  return retoExercises(m).every((ex) => r[ex as 'pushups' | 'squats'] >= RETO_TARGET);
};

export interface RetoStreak {
  current: number;
  best: number;
  todayDone: boolean;
}

/**
 * Racha de días cumplidos. Hoy sin terminar no la corta (el día no cerró): cuenta desde ayer.
 * `from` = desde cuándo se mide (activación del reto); antes no hay días que contar.
 */
export function retoStreak(sets: readonly StrengthSet[], today: DayKey, m: RetoMode, from: DayKey): RetoStreak {
  const done = new Set<DayKey>();
  const days = new Set(sets.map((s) => s.date));
  for (const d of days) if (d >= from && d <= today && retoDone(sets, d, m)) done.add(d);
  const todayDone = done.has(today);
  let current = 0;
  for (let d = todayDone ? today : addDays(today, -1); done.has(d); d = addDays(d, -1)) current++;
  let best = 0;
  let run = 0;
  for (let d = from; d <= today; d = addDays(d, 1)) {
    run = done.has(d) ? run + 1 : 0;
    best = Math.max(best, run);
  }
  return { current, best, todayDone };
}

/** Lo que tendría que llevar a esta hora para llegar a 100 repartido entre las 8 y las 22. */
export function retoExpected(now: Date): number {
  const h = now.getHours() + now.getMinutes() / 60;
  const f = Math.max(0, Math.min(1, (h - RETO_FROM_H) / (RETO_TO_H - RETO_FROM_H)));
  return Math.round(RETO_TARGET * f);
}

export type RetoDayStatus = 'done' | 'partial' | 'none' | 'off';

/** Últimos 7 días (el más viejo primero). */
export function retoWeek(sets: readonly StrengthSet[], today: DayKey, m: RetoMode, from: DayKey): { day: DayKey; status: RetoDayStatus }[] {
  return Array.from({ length: 7 }, (_, i) => {
    const day = addDays(today, i - 6);
    if (day < from) return { day, status: 'off' as const };
    if (retoDone(sets, day, m)) return { day, status: 'done' as const };
    const r = retoReps(sets, day);
    return { day, status: retoExercises(m).some((ex) => r[ex as 'pushups' | 'squats'] > 0) ? ('partial' as const) : ('none' as const) };
  });
}
