import { weekStart, type DayKey } from '@/core/time/dates';
import type { Step } from './timeline';
import type { Workout } from './workout';

export type RestActivity = 'walk' | 'mobility' | 'bike';

export const REST_ACTIVITIES: Record<RestActivity, { label: string; met: number }> = {
  walk: { label: 'Caminata', met: 3.5 },
  mobility: { label: 'Movilidad', met: 2.5 },
  bike: { label: 'Bici suave', met: 4 },
};
export const REST_ACTIVITY_IDS = Object.keys(REST_ACTIVITIES) as RestActivity[];

/** Mínimo para que el descanso activo cuente. */
export const ACTIVE_REST_MIN = 20;
/** Cuántos días por semana (lunes a domingo) puede salvar el descanso activo. Uno: no es una excusa. */
export const ACTIVE_REST_PER_WEEK = 1;
export const ACTIVE_REST_RANGE = { min: 10, max: 120, step: 5 } as const;

export const restKcal = (a: RestActivity, min: number, kg: number) => Math.round(((REST_ACTIVITIES[a].met * kg * min) / 60) * 10) / 10;

const qualifies = (w: Workout) => w.kind === 'activeRest' && w.totalS >= ACTIVE_REST_MIN * 60;

/**
 * Días de la semana de `day` que el descanso activo salva: los primeros ACTIVE_REST_PER_WEEK días
 * (en orden) con una sesión de ≥ 20 min. El resto suma kcal pero no salva nada.
 */
export function creditedRestDays(list: readonly Workout[], day: DayKey): DayKey[] {
  const ws = weekStart(day);
  const days = [...new Set(list.filter((w) => qualifies(w) && weekStart(w.date) === ws).map((w) => w.date))].sort();
  return days.slice(0, ACTIVE_REST_PER_WEEK);
}

export const activeRestCredit = (list: readonly Workout[], day: DayKey) => creditedRestDays(list, day).includes(day);

/** Cupo de la semana: usado y si todavía queda para `day`. */
export function restQuota(list: readonly Workout[], day: DayKey): { used: number; left: number; creditedDay: DayKey | null } {
  const c = creditedRestDays(list, day);
  return { used: c.length, left: Math.max(0, ACTIVE_REST_PER_WEEK - c.length), creditedDay: c[0] ?? null };
}

/** Movilidad guiada: 10 bloques de 2 min, sin pausas (cambio en el lugar). */
export const MOBILITY_STEPS: Step[] = [
  { kind: 'prep', s: 10 },
  ...(['arms', 'hips', 'legSwings', 'buttKicks', 'quad', 'hamstring', 'calf', 'hipFlexor', 'glute', 'child'] as const).map((move, i) => ({
    kind: 'work' as const,
    s: 120,
    move,
    tag: `${i + 1}/10`,
  })),
];
