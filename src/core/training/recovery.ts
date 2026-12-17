import { addDays, weekStart, type DayKey } from '@/core/time/dates';
import type { LoadLevel } from './load';
import type { Workout } from './workout';
import { int } from '@/core/format/number';

/**
 * Día de recuperación: un día entero sin entrenar que NO rompe la racha, pero sólo si los datos lo justifican
 * (sobrecarga, carga alta, 7 días sin bajar o deuda de sueño) y se cumple el protocolo. Uno por semana (lunes a domingo).
 */
export const RECOVERY_PER_WEEK = 1;
export const RECOVERY_MOVE_MIN = 10;
export const RECOVERY_STEPS = 5000;
export const SLEEP_DEBT_H = 5;
/** Más que esto ya no es recuperar: es entrenar. */
export const HARD_KM = 5;

export interface RecoveryMark {
  /** cuándo se activó */
  at: number;
  /** qué dato lo justificó al activarlo */
  why: string;
}

export function parseRecoveryMark(v: unknown): RecoveryMark | null {
  const r = v as Partial<RecoveryMark> | null;
  if (!r || typeof r.at !== 'number' || !Number.isFinite(r.at) || typeof r.why !== 'string') return null;
  return { at: r.at, why: r.why.slice(0, 120) };
}

/** ¿Hay algo que recuperar? Si no, no se habilita. */
export function recoveryJustified(o: { level: LoadLevel; noRest: boolean; sleepDebtH: number; pain?: { level: number; name: string } | null }): { ok: true; why: string } | { ok: false; why: string } {
  if (o.pain && o.pain.level >= 5) return { ok: true, why: `Dolor en ${o.pain.name.toLowerCase()} (${o.pain.level}/10)` };
  if (o.level === 'overload') return { ok: true, why: 'Sobrecarga de entrenamiento' };
  if (o.noRest) return { ok: true, why: '7 días seguidos sin bajar' };
  if (o.level === 'caution') return { ok: true, why: 'Carga alta' };
  if (o.sleepDebtH >= SLEEP_DEBT_H) return { ok: true, why: `Deuda de sueño de ${int(o.sleepDebtH)} h` };
  return { ok: false, why: 'Carga en zona y sueño en orden: no hay nada que recuperar. Hoy se entrena.' };
}

export interface RecoveryProtocol {
  water: boolean;
  move: boolean;
  /** nada de sesiones duras (no se exige para salvar el día, se avisa) */
  easy: boolean;
}

const LIGHT: ReadonlySet<Workout['kind']> = new Set(['activeRest', 'cooldown', 'warmup']);

export function recoveryProtocol(o: { day: DayKey; waterMl: number; waterGoalMl: number; steps: number; workouts: readonly Workout[]; kmRun: number }): RecoveryProtocol {
  const lightMin = o.workouts.filter((w) => w.date === o.day && LIGHT.has(w.kind)).reduce((a, w) => a + w.totalS / 60, 0);
  const hard = o.workouts.some((w) => w.date === o.day && (w.kind === 'hiit' || w.kind === 'express' || w.kind === 'test'));
  return {
    water: o.waterMl >= o.waterGoalMl,
    move: lightMin >= RECOVERY_MOVE_MIN || o.steps >= RECOVERY_STEPS,
    easy: !hard && o.kmRun <= HARD_KM,
  };
}

/** El primer día marcado de cada semana es el que tiene cupo. */
export function recoveryHasQuota(marked: (d: DayKey) => boolean, day: DayKey): boolean {
  const ws = weekStart(day);
  for (let d = ws; d < day; d = addDays(d, 1)) if (marked(d)) return false;
  return true;
}

/** El día cuenta como cumplido si estaba marcado, tenía cupo y se hizo el protocolo (agua y movimiento suave). */
export const recoveryCredited = (o: { marked: boolean; quota: boolean; protocol: RecoveryProtocol }) => o.marked && o.quota && o.protocol.water && o.protocol.move;
