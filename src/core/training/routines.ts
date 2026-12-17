import type { MoveId } from './moves';
import type { Step } from './timeline';

export type RoutineId = 'express10' | 'express15';

export interface RoutineDef {
  id: RoutineId;
  label: string;
  /** descripción corta para el selector */
  detail: string;
  steps: Step[];
}

export const PREP_S = 10;

/** Arma bloques trabajo/descanso: `rounds` vueltas por la lista, sin descanso después del último trabajo. */
export function circuit(moves: readonly MoveId[], workS: number, restS: number, rounds = 1, roundRestS = restS): Step[] {
  const out: Step[] = [{ kind: 'prep', s: PREP_S }];
  for (let r = 0; r < rounds; r++) {
    moves.forEach((move, i) => {
      out.push({ kind: 'work', s: workS, move, ...(rounds > 1 ? { tag: `Vuelta ${r + 1}/${rounds}` } : {}) });
      const lastOfRound = i === moves.length - 1;
      const last = lastOfRound && r === rounds - 1;
      if (!last) out.push({ kind: 'rest', s: lastOfRound ? roundRestS : restS });
    });
  }
  return out;
}

export const ROUTINES: Record<RoutineId, RoutineDef> = {
  express10: {
    id: 'express10',
    label: 'Quema 10',
    detail: '10 ejercicios · 50 s a fondo / 10 s de cambio',
    steps: circuit(['jacks', 'squats', 'pushups', 'climbers', 'lunges', 'burpees', 'knees', 'situps', 'skaters', 'plank'], 50, 10),
  },
  express15: {
    id: 'express15',
    label: 'Quema 15',
    detail: '3 vueltas × 5 · 45 s / 15 s, 30 s entre vueltas',
    steps: circuit(['jacks', 'squats', 'pushups', 'climbers', 'burpees'], 45, 15, 3, 30),
  },
};

export const ROUTINE_IDS = Object.keys(ROUTINES) as RoutineId[];
