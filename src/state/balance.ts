import { balanceSeries, dayRange, type Balance, type EnergyDay } from '@/core/chart/balance';
import { dailyBudget } from '@/core/mission/metabolism';
import { addDays, type DayKey } from '@/core/time/dates';
import { factsFor, type Sources } from './ledger';
import { weightAt } from './weights';

export const BALANCE_DAYS = 30;

/** Energía de un día: hechos del libro + gasto (TDEE) con el peso de ese día. */
export function energyOn(day: DayKey, src: Sources): EnergyDay | null {
  const bio = src.profile.bio;
  if (!bio) return null;
  const f = factsFor(day, src);
  if (f.limit === null) return null;
  const tdee = dailyBudget(f.bodyKg, bio, 0, new Date(`${day}T12:00:00`)).tdee;
  return { day, logged: f.foodEntries > 0, eaten: f.eaten, limit: f.limit, burned: f.burned, tdee };
}

/** Últimos 30 días desde el inicio de la misión, con peso real del período. */
export function balanceFor(today: DayKey, src: Sources, missionStart: DayKey): Balance | null {
  if (!src.profile.bio) return null;
  const start = addDays(today, -(BALANCE_DAYS - 1));
  const from = missionStart > start ? missionStart : start;
  const days = dayRange(from, today)
    .map((d) => energyOn(d, src))
    .filter((d): d is EnergyDay => d !== null);
  // pesaje del día anterior al período → último pesaje (sin hoy, que no está cerrado)
  const hasWeights = src.weights.some((w) => w.date >= from);
  const realKg = hasWeights ? weightAt(src.weights, addDays(today, -1), src.profile.startWeight) - weightAt(src.weights, addDays(from, -1), src.profile.startWeight) : null;
  return balanceSeries(days, today, realKg);
}
