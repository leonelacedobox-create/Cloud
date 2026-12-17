import type { DayKey } from '@/core/time/dates';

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
  stepsChecked: boolean;
  bodyKg: number;
}

/** Penalizaciones en km. */
export const PENALTY = {
  noTrainKm: 3,
  noLogKm: 5,
  roundTo: 0.1,
} as const;

/** Entrenó si corrió ≥1 km o ≥15 min, hizo fuerza, o marcó 10.000 pasos. */
export const didTrain = (f: DayFacts) => f.kmRun >= 1 || f.minutesTrained >= 15 || f.strengthSessions > 0 || f.stepsChecked;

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
  return { ...base, status: reasons.length ? 'fail' : 'ok', deficitOk, limit: f.limit, penaltyKm: Math.round(penaltyKm * 10) / 10, reasons };
}

export const REASON_TEXT: Record<FailReason, string> = {
  over: 'Te pasaste de calorías',
  noTrain: 'No entrenaste',
  noLog: 'No registraste comida',
};
