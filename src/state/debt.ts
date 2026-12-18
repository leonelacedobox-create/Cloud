import { computeDebt, type DebtInfo } from '@/core/discipline/debt';
import { computePlan } from '@/core/mission/deficit';
import { dailyBudget } from '@/core/mission/metabolism';
import type { DayKey } from '@/core/time/dates';
import { activityOn } from './exercise';
import { missionStartDay, type Discipline } from './ledger';
import { weightAt } from './weights';

type DebtView = DebtInfo & { baseKm: number };
type ExtraDebt = (runs: Discipline['src']['runs']) => Readonly<Record<DayKey, number>>;

const NONE: Readonly<Record<DayKey, number>> = {};
let extraOf: ExtraDebt = () => NONE;
let memo: { d: Discipline; today: DayKey; extra: Readonly<Record<DayKey, number>>; v: DebtView } | null = null;

/**
 * Castigos de fuera del libro diario, por día (el add-on de evacuación: baja en combate con deuda). La función debe
 * devolver el mismo objeto mientras no cambie nada (es la llave del memo).
 */
export function setExtraDebt(f: ExtraDebt) {
  extraOf = f;
  memo = null;
}

/** Deuda en km a partir de la disciplina (memo por referencia). */
export function debtOf(d: Discipline, today: DayKey): DebtView {
  const extra = extraOf(d.src.runs);
  if (memo && memo.d === d && memo.today === today && memo.extra === extra) return memo.v;
  const { profile, runs, weights } = d.src;
  const kg = weightAt(weights, today, profile.startWeight);
  const base = profile.bio
    ? dailyBudget(kg, profile.bio, computePlan(kg, profile.targetWeight, profile.deadline, today).dailyDeficitKcal).exerciseShortfall / (kg * 1.036)
    : 0;
  const v = { ...computeDebt(d.ledger, (day) => activityOn(day, runs).km, missionStartDay(profile), today, base, extra), baseKm: base };
  memo = { d, today, extra, v };
  return v;
}
