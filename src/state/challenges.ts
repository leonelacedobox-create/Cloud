import { progressOf, weekChallenges, type ChallengeHistory, type ChallengeProgress, type WeekStats } from '@/core/challenges/challenges';
import { SLEEP_MIN_H, waterGoalMl } from '@/core/discipline/checklist';
import { evaluateDay, type DayVerdict } from '@/core/discipline/verdict';
import { strengthDay } from '@/core/strength/strength';
import { addDays, dayKey, weekStart, type DayKey } from '@/core/time/dates';
import { getDay } from './days';
import { factsFor, useDiscipline, type Sources } from './ledger';
import { weightAt } from './weights';

/** Estadísticas de la semana que arranca en `ws`, hasta `until` inclusive. */
export function weekStats(ws: DayKey, until: DayKey, src: Sources, ledger: Readonly<Record<DayKey, DayVerdict>>, today: DayKey): WeekStats {
  const we = addDays(ws, 6);
  const last = until < we ? until : we;
  const s: WeekStats = { km: 0, deficitDays: 0, waterDays: 0, pushups: 0, weighins: 0, longestRunKm: 0, strengthDays: 0, cleanDays: 0 };
  const strength = src.strength ?? [];
  for (let d = ws; d <= last; d = addDays(d, 1)) {
    const v = d === today ? evaluateDay(factsFor(d, src)) : ledger[d];
    const log = getDay(src.days, d);
    const waterOk = log.waterMl > 0 && log.waterMl >= waterGoalMl(weightAt(src.weights, d, src.profile.startWeight));
    const deficitOk = !!v && v.status !== 'void' && v.deficitOk;
    if (deficitOk) s.deficitDays++;
    if (waterOk) s.waterDays++;
    const st = strengthDay(strength, d);
    s.pushups += st.byEx.pushups;
    if (st.valid) s.strengthDays++;
    if (v && deficitOk && v.trained && waterOk && (log.sleepH ?? 0) >= SLEEP_MIN_H) s.cleanDays++;
  }
  for (const r of src.runs) {
    if (r.date < ws || r.date > last) continue;
    const km = r.distanceM / 1000;
    s.km += km;
    if (km > s.longestRunKm) s.longestRunKm = km;
  }
  s.km = Math.round(s.km * 100) / 100;
  s.weighins = src.weights.filter((w) => w.date >= ws && w.date <= last).length;
  return s;
}

/** Historial de las 4 semanas previas a `ws`. */
export function historyBefore(ws: DayKey, src: Sources): ChallengeHistory {
  const from = addDays(ws, -28);
  let km = 0;
  let longest = 0;
  for (const r of src.runs) {
    if (r.date < from || r.date >= ws) continue;
    km += r.distanceM / 1000;
    longest = Math.max(longest, r.distanceM / 1000);
  }
  return { avgWeeklyKm: km / 4, longestRunKm: longest };
}

export interface WeekChallenges {
  weekStart: DayKey;
  current: ChallengeProgress[];
  previous: ChallengeProgress[] | null;
}

export function challengesFor(today: DayKey, src: Sources, ledger: Readonly<Record<DayKey, DayVerdict>>, missionStart: DayKey): WeekChallenges {
  const ws = weekStart(today);
  const current = progressOf(weekChallenges(ws, historyBefore(ws, src)), weekStats(ws, today, src, ledger, today));
  const pws = addDays(ws, -7);
  const previous =
    addDays(pws, 6) >= missionStart
      ? progressOf(weekChallenges(pws, historyBefore(pws, src)), weekStats(pws, addDays(pws, 6), src, ledger, today))
      : null;
  return { weekStart: ws, current, previous };
}

let memo: { d: unknown; today: DayKey; v: WeekChallenges } | null = null;

export function useChallenges(today: DayKey = dayKey()): WeekChallenges | null {
  const d = useDiscipline(today);
  if (!d) return null;
  if (memo && memo.d === d && memo.today === today) return memo.v;
  const v = challengesFor(today, d.src, d.ledger, dayKey(new Date(d.src.profile.startDate)));
  memo = { d, today, v };
  return v;
}
