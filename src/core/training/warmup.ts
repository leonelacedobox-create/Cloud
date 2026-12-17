import type { MoveId } from './moves';
import { PREP_S } from './routines';
import type { Step } from './timeline';
import type { Workout, WorkoutKind } from './workout';

const flow = (moves: readonly [MoveId, number][], tagged = true): Step[] => [
  { kind: 'prep', s: PREP_S },
  ...moves.map(([move, s], i) => ({ kind: 'work' as const, s, move, ...(tagged ? { tag: `${i + 1}/${moves.length}` } : {}) })),
];

/** Calentamiento dinámico, sin pausas: sube pulsaciones y mueve las articulaciones que usa la carrera. */
export const WARMUPS = {
  short: {
    label: 'Calentar 3′',
    steps: flow([
      ['jog', 45],
      ['arms', 20],
      ['legSwings', 30],
      ['hips', 20],
      ['buttKicks', 30],
      ['knees', 25],
    ]),
  },
  full: {
    label: 'Calentar 5′',
    steps: flow([
      ['jog', 60],
      ['arms', 30],
      ['legSwings', 40],
      ['hips', 30],
      ['lunges', 30],
      ['squats', 20],
      ['buttKicks', 30],
      ['knees', 30],
      ['skaters', 20],
    ]),
  },
} as const;
export type WarmupId = keyof typeof WARMUPS;

/** Enfriamiento: trote suave y estiramientos estáticos de lo que más carga la carrera. */
export const COOLDOWN = {
  label: 'Enfriar 5′',
  steps: flow([
    ['jog', 60],
    ['quad', 40],
    ['hamstring', 40],
    ['calf', 40],
    ['hipFlexor', 40],
    ['glute', 40],
    ['child', 30],
  ]),
};

/** Un calentamiento sirve 30 minutos; después el cuerpo ya se enfrió. */
export const WARM_VALID_MIN = 30;

/** Minutos desde la última sesión de este tipo terminada (null si no hubo dentro de `withinMin`). */
export function minutesSince(list: readonly Workout[], kind: WorkoutKind, now: number, withinMin: number): number | null {
  let last: number | null = null;
  for (const w of list) if (w.kind === kind && (last === null || w.ts > last)) last = w.ts;
  if (last === null) return null;
  const m = Math.max(0, Math.floor((now - last) / 60_000));
  return m <= withinMin ? m : null;
}
