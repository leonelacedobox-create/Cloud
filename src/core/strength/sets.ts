import type { DayKey } from '@/core/time/dates';
import { EXERCISE_IDS, EXERCISES, MAX_AMOUNT, type Exercise, type StrengthSet } from './strength';

/** Plan del día por ejercicio: series × repeticiones (o segundos en la plancha). */
export interface SetTarget {
  sets: number;
  reps: number;
}
export type SetPlan = Record<Exercise, SetTarget>;

export const DEFAULT_SET_PLAN: SetPlan = {
  pushups: { sets: 4, reps: 15 },
  situps: { sets: 4, reps: 20 },
  squats: { sets: 4, reps: 20 },
  plank: { sets: 3, reps: 60 },
};

export const SETS_RANGE = { min: 1, max: 10 } as const;
export const repStep = (ex: Exercise) => (EXERCISES[ex].mode === 'time' ? 15 : 5);
export const repMin = (ex: Exercise) => (EXERCISES[ex].mode === 'time' ? 15 : 5);
export const repMax = (ex: Exercise) => (EXERCISES[ex].mode === 'time' ? 600 : 200);

const okTarget = (ex: Exercise, t: unknown): t is SetTarget => {
  const v = t as Partial<SetTarget> | null;
  return (
    !!v &&
    Number.isInteger(v.sets) &&
    (v.sets as number) >= SETS_RANGE.min &&
    (v.sets as number) <= SETS_RANGE.max &&
    Number.isInteger(v.reps) &&
    (v.reps as number) >= repMin(ex) &&
    (v.reps as number) <= Math.min(repMax(ex), MAX_AMOUNT[EXERCISES[ex].mode])
  );
};

export function parseSetPlan(v: unknown): SetPlan {
  const r = (typeof v === 'object' && v !== null ? v : {}) as Record<string, unknown>;
  const out = { ...DEFAULT_SET_PLAN };
  for (const ex of EXERCISE_IDS) if (okTarget(ex, r[ex])) out[ex] = { sets: (r[ex] as SetTarget).sets, reps: (r[ex] as SetTarget).reps };
  return out;
}

export function adjustTarget(plan: SetPlan, ex: Exercise, field: 'sets' | 'reps', dir: 1 | -1): SetPlan {
  const t = plan[ex];
  const next =
    field === 'sets'
      ? { ...t, sets: Math.max(SETS_RANGE.min, Math.min(SETS_RANGE.max, t.sets + dir)) }
      : { ...t, reps: Math.max(repMin(ex), Math.min(repMax(ex), t.reps + dir * repStep(ex))) };
  return { ...plan, [ex]: next };
}

export interface SetProgress {
  /** cantidades de cada serie de hoy, en orden */
  done: number[];
  target: SetTarget;
  /** series que llegaron al objetivo de reps */
  hit: number;
  /** cerró todas las series del plan llegando al objetivo */
  complete: boolean;
  /** número de la próxima serie (1-based), tope = series del plan + extras */
  nextN: number;
}

export function setProgress(sets: readonly StrengthSet[], day: DayKey, ex: Exercise, plan: SetPlan): SetProgress {
  const done = sets
    .filter((s) => s.date === day && s.ex === ex)
    .sort((a, b) => a.ts - b.ts)
    .map((s) => s.amount);
  const target = plan[ex];
  const hit = done.filter((a) => a >= target.reps).length;
  return { done, target, hit, complete: hit >= target.sets, nextN: done.length + 1 };
}

/** Mejor serie histórica de un ejercicio (antes de `beforeTs` si se pasa). */
export function bestSet(sets: readonly StrengthSet[], ex: Exercise, beforeTs = Infinity): { amount: number; date: DayKey } | null {
  let best: StrengthSet | null = null;
  for (const s of sets) if (s.ex === ex && s.ts < beforeTs && (!best || s.amount > best.amount)) best = s;
  return best ? { amount: best.amount, date: best.date } : null;
}

/** Récord nuevo: supera la mejor serie anterior (la primera serie de la historia no cuenta como récord). */
export function isNewBest(sets: readonly StrengthSet[], ex: Exercise, amount: number, ts: number): boolean {
  const prev = bestSet(sets, ex, ts);
  return !!prev && amount > prev.amount;
}
