import { computeDebt, type DebtInfo } from '@/core/discipline/debt';
import { computePlan } from '@/core/mission/deficit';
import { dailyBudget } from '@/core/mission/metabolism';
import type { DayKey } from '@/core/time/dates';
import { activityOn } from './exercise';
import { missionStartDay, type Discipline } from './ledger';
import { weightAt } from './weights';

export type DebtView = DebtInfo & { baseKm: number };

let memo: { d: Discipline; today: DayKey; v: DebtView } | null = null;

/** Deuda en km a partir de la disciplina (memo por referencia). */
export function debtOf(d: Discipline, today: DayKey): DebtView {
  if (memo && memo.d === d && memo.today === today) return memo.v;
  const { profile, runs, weights } = d.src;
  const kg = weightAt(weights, today, profile.startWeight);
  const base = profile.bio
    ? dailyBudget(kg, profile.bio, computePlan(kg, profile.targetWeight, profile.deadline, today).dailyDeficitKcal).exerciseShortfall / (kg * 1.036)
    : 0;
  const v = { ...computeDebt(d.ledger, (day) => activityOn(day, runs).km, missionStartDay(profile), today, base), baseKm: base };
  memo = { d, today, v };
  return v;
}
