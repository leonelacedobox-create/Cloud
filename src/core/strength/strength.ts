import { onDate } from '@/core/time/byDate';
import type { DayKey } from '@/core/time/dates';

export type Exercise = 'pushups' | 'situps' | 'squats' | 'plank';

export interface ExerciseDef {
  label: string;
  short: string;
  mode: 'reps' | 'time';
  /** Equivalente metabólico (calistenia: vigorosa ~8, moderada ~3.8–5). */
  met: number;
  /** Segundos por repetición (para estimar tiempo bajo tensión). */
  secPerRep: number;
}

export const EXERCISES: Record<Exercise, ExerciseDef> = {
  pushups: { label: 'Flexiones', short: 'Flex.', mode: 'reps', met: 8, secPerRep: 2 },
  situps: { label: 'Abdominales', short: 'Abd.', mode: 'reps', met: 5, secPerRep: 2.5 },
  squats: { label: 'Sentadillas', short: 'Sent.', mode: 'reps', met: 5.5, secPerRep: 2.5 },
  plank: { label: 'Plancha', short: 'Plan.', mode: 'time', met: 4, secPerRep: 1 },
};

export const EXERCISE_IDS = Object.keys(EXERCISES) as Exercise[];

export interface StrengthSet {
  id: string;
  date: DayKey;
  ts: number;
  ex: Exercise;
  /** reps (modo reps) o segundos (plancha) */
  amount: number;
  kcal: number;
}

/** Fuerza cuenta como entrenamiento del día con ≥100 reps equivalentes (1 rep = 1; 2 s de plancha = 1). */
export const STRENGTH_MIN_EQ = 100;
export const REST_S = 60;
export const MAX_AMOUNT = { reps: 500, time: 1800 } as const;

export const secondsOf = (ex: Exercise, amount: number) => (EXERCISES[ex].mode === 'time' ? amount : amount * EXERCISES[ex].secPerRep);

/** kcal = MET × kg × horas. */
export const setKcal = (ex: Exercise, amount: number, kg: number) => (EXERCISES[ex].met * kg * secondsOf(ex, amount)) / 3600;

export const repEquivalent = (ex: Exercise, amount: number) => (EXERCISES[ex].mode === 'time' ? amount / 2 : amount);

export function validSetAmount(ex: Exercise, amount: number): boolean {
  return Number.isInteger(amount) && amount > 0 && amount <= MAX_AMOUNT[EXERCISES[ex].mode];
}

export interface StrengthDay {
  sets: number;
  eq: number;
  kcal: number;
  minutes: number;
  byEx: Record<Exercise, number>;
  valid: boolean;
}

export function strengthDay(sets: readonly StrengthSet[], day: DayKey): StrengthDay {
  const byEx: Record<Exercise, number> = { pushups: 0, situps: 0, squats: 0, plank: 0 };
  let n = 0;
  let eq = 0;
  let kcal = 0;
  let secs = 0;
  for (const s of onDate(sets, day)) {
    n++;
    byEx[s.ex] += s.amount;
    eq += repEquivalent(s.ex, s.amount);
    kcal += s.kcal;
    secs += secondsOf(s.ex, s.amount);
  }
  return { sets: n, eq, kcal, minutes: secs / 60, byEx, valid: eq >= STRENGTH_MIN_EQ };
}

export function parseSet(v: unknown): StrengthSet | null {
  const s = v as Partial<StrengthSet> | null;
  if (!s || typeof s.id !== 'string' || typeof s.date !== 'string' || typeof s.ts !== 'number') return null;
  if (!s.ex || !(s.ex in EXERCISES) || typeof s.amount !== 'number' || typeof s.kcal !== 'number') return null;
  return { id: s.id, date: s.date, ts: s.ts, ex: s.ex, amount: s.amount, kcal: s.kcal };
}
