import type { DayKey } from '@/core/time/dates';
import { SHIELD_PENALTY_X } from './weekendShield';
import { WORKOUT_MIN_MIN } from '@/core/training/workout';

export type FailReason = 'over' | 'noTrain' | 'noLog';

/** Veredicto cerrado de un día de misión. */
export interface DayVerdict {
  day: DayKey;
  status: 'ok' | 'fail' | 'void'; // void = sin datos suficientes para juzgar (sin biometría)
  logged: boolean;
  deficitOk: boolean;
  trained: boolean;
  eaten: number;
  limit: number;
  burned: number;
  kmRun: number;
  penaltyKm: number;
  reasons: FailReason[];
  /** día con escudo de fin de semana: límite −10 % y castigo doble */
  shield?: boolean;
}

export interface DayFacts {
  day: DayKey;
  eaten: number;
  foodEntries: number;
  limit: number | null; // null = sin biometría
  burned: number;
  kmRun: number;
  minutesTrained: number;
  strengthSessions: number;
  /** minutos de rutinas/HIIT/pruebas (calentar y enfriar no cuentan) */
  workoutMin?: number;
  /** día salvado por descanso activo (cupo semanal) */
  activeRest?: boolean;
  /** día de recuperación justificado, con cupo y protocolo cumplido */
  recovery?: boolean;
  stepsChecked: boolean;
  bodyKg: number;
  /** escudo de fin de semana activo ese día (el límite ya viene recortado) */
  shield?: boolean;
}

/** Penalizaciones en km. */
export const PENALTY = {
  noTrainKm: 3,
  noLogKm: 5,
  roundTo: 0.1,
} as const;

/** Entrenó si corrió ≥1 km o ≥15 min, hizo fuerza, ≥10 min de rutina/HIIT, descanso activo o recuperación con cupo, o marcó 10.000 pasos. */
export const didTrain = (f: DayFacts) =>
  f.kmRun >= 1 || f.minutesTrained >= 15 || f.strengthSessions > 0 || (f.workoutMin ?? 0) >= WORKOUT_MIN_MIN || !!f.activeRest || !!f.recovery || f.stepsChecked;

const roundUp = (v: number) => Math.ceil(v / PENALTY.roundTo) * PENALTY.roundTo;

export function evaluateDay(f: DayFacts): DayVerdict {
  const logged = f.foodEntries > 0;
  const trained = didTrain(f);
  const base = { day: f.day, logged, trained, eaten: f.eaten, burned: f.burned, kmRun: f.kmRun };
  if (f.limit === null) return { ...base, status: 'void', deficitOk: false, limit: 0, penaltyKm: 0, reasons: [] };

  const excess = f.eaten - (f.limit + f.burned);
  const deficitOk = logged && excess <= 0;
  const reasons: FailReason[] = [];
  let penaltyKm = 0;
  if (!logged) {
    reasons.push('noLog');
    penaltyKm += PENALTY.noLogKm;
  } else if (excess > 0) {
    reasons.push('over');
    penaltyKm += roundUp(excess / (f.bodyKg * 1.036));
  }
  if (!trained) {
    reasons.push('noTrain');
    penaltyKm += PENALTY.noTrainKm;
  }
  if (f.shield) penaltyKm *= SHIELD_PENALTY_X;
  return { ...base, status: reasons.length ? 'fail' : 'ok', deficitOk, limit: f.limit, penaltyKm: Math.round(penaltyKm * 10) / 10, reasons, ...(f.shield ? { shield: true } : {}) };
}

export const REASON_TEXT: Record<FailReason, string> = {
  over: 'Te pasaste de calorías',
  noTrain: 'No entrenaste',
  noLog: 'No registraste comida',
};
