import { dec } from '@/core/format/number';
export type GoalType = 'distance' | 'time' | 'kcal';

export interface Goal {
  type: GoalType;
  /** distancia en m · tiempo en ms · kcal */
  value: number;
}

export const GOAL_LABEL: Record<GoalType, string> = { distance: 'Distancia', time: 'Tiempo', kcal: 'Calorías' };

/** Valores rápidos por tipo (en la unidad que ve el usuario: km, min, kcal). */
export const GOAL_PRESETS: Record<GoalType, number[]> = {
  distance: [3, 5, 8, 10],
  time: [20, 30, 45, 60],
  kcal: [200, 350, 500, 800],
};

export const GOAL_UNIT: Record<GoalType, string> = { distance: 'KM', time: 'MIN', kcal: 'KCAL' };

/** Unidad visible → interna. */
export function goalFromUser(type: GoalType, v: number): Goal {
  return { type, value: type === 'distance' ? v * 1000 : type === 'time' ? v * 60_000 : v };
}

/** Interna → unidad visible. */
export function goalToUser(g: Goal): number {
  return g.type === 'distance' ? g.value / 1000 : g.type === 'time' ? g.value / 60_000 : g.value;
}

export function isGoal(v: unknown): v is Goal {
  const g = v as Partial<Goal> | null;
  return !!g && (g.type === 'distance' || g.type === 'time' || g.type === 'kcal') && typeof g.value === 'number' && g.value > 0;
}

export interface GoalProgress {
  fraction: number; // 0..1+
  done: boolean;
  remaining: number; // en unidad interna
}

export function goalProgress(g: Goal, distanceM: number, elapsedMs: number, kcal: number): GoalProgress {
  const cur = g.type === 'distance' ? distanceM : g.type === 'time' ? elapsedMs : kcal;
  const fraction = g.value > 0 ? cur / g.value : 0;
  return { fraction, done: fraction >= 1, remaining: Math.max(0, g.value - cur) };
}

export function fmtGoal(g: Goal): string {
  const v = goalToUser(g);
  return `${g.type === 'distance' ? dec(v, v % 1 ? 1 : 0) : Math.round(v)} ${GOAL_UNIT[g.type]}`;
}
