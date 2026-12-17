import { STORAGE_KEYS } from '@/config/app';
import { computePlan } from '@/core/mission/deficit';
import { dailyBudget } from '@/core/mission/metabolism';
import { computeStreak } from '@/core/discipline/streak';
import { shieldLimit, shieldOn } from '@/core/discipline/weekendShield';
import { settingsStore, shieldFromOf } from './settings';
import { evaluateDay, type DayFacts, type DayVerdict } from '@/core/discipline/verdict';
import type { RunRecord } from '@/core/run/record';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { addDays, dayKey, isDayKey, type DayKey } from '@/core/time/dates';
import { daysStore, eatenKcal, getDay, type DaysState } from './days';
import { activityOn } from './exercise';
import { profileStore, type Profile } from './profile';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import type { StrengthSet } from '@/core/strength/strength';
import { weightAt, weightsStore, type WeightEntry } from './weights';

export interface Sources {
  profile: Profile;
  weights: readonly WeightEntry[];
  days: DaysState;
  runs: readonly RunRecord[];
  strength?: readonly StrengthSet[];
  /** día desde el que rige el escudo de fin de semana (null = apagado) */
  shieldFrom?: DayKey | null;
}

/** Hechos de un día a partir de todos los registros. */
export function factsFor(day: DayKey, src: Sources): DayFacts {
  const { profile } = src;
  const bodyKg = weightAt(src.weights, day, profile.startWeight);
  const log = getDay(src.days, day);
  const act = activityOn(day, src.runs, src.strength);
  const shield = shieldOn(day, src.shieldFrom);
  const base = profile.bio
    ? Math.round(dailyBudget(bodyKg, profile.bio, computePlan(bodyKg, profile.targetWeight, profile.deadline, day).dailyDeficitKcal, new Date(`${day}T12:00:00`)).dailyLimit)
    : null;
  const limit = base !== null && shield ? shieldLimit(base) : base;
  return {
    day,
    eaten: eatenKcal(log),
    foodEntries: log.food.length,
    limit,
    burned: Math.round(act.kcal),
    kmRun: act.km,
    minutesTrained: act.minutes,
    strengthSessions: act.strength.valid ? 1 : 0,
    stepsChecked: !!log.checks.steps,
    bodyKg,
    ...(shield ? { shield } : {}),
  };
}

const parseVerdict = (v: unknown): DayVerdict | null => {
  const r = v as Partial<DayVerdict> | null;
  return r && isDayKey(r.day) && (r.status === 'ok' || r.status === 'fail' || r.status === 'void') && Array.isArray(r.reasons) ? (r as DayVerdict) : null;
};

/** Días cerrados. Los últimos 7 se re-evalúan (cargas tardías); los más viejos quedan congelados. */
export const ledgerStore = createPersistedStore<Record<DayKey, DayVerdict>>({
  key: STORAGE_KEYS.ledger,
  version: 1,
  initial: {},
  parse: (d) => {
    if (typeof d !== 'object' || d === null) return null;
    const out: Record<DayKey, DayVerdict> = {};
    for (const [k, v] of Object.entries(d)) {
      const pv = parseVerdict(v);
      if (pv && pv.day === k) out[k] = pv;
    }
    return out;
  },
});

export const REOPEN_DAYS = 7;

export const missionStartDay = (p: Profile) => dayKey(new Date(p.startDate));

/** Cierra (o re-evalúa) los días pasados de la misión. */
export function closeLedger(src: Sources, ledger: Record<DayKey, DayVerdict>, today: DayKey): Record<DayKey, DayVerdict> {
  const start = missionStartDay(src.profile);
  const reopenFrom = addDays(today, -REOPEN_DAYS);
  const next = { ...ledger };
  for (const k of Object.keys(next)) if (k < start || k >= today) delete next[k];
  for (let d = start; d < today; d = addDays(d, 1)) {
    if (next[d] && d < reopenFrom) continue;
    next[d] = evaluateDay(factsFor(d, src));
  }
  return next;
}

export function syncLedger(today: DayKey = dayKey()) {
  const profile = profileStore.get();
  if (!profile) return;
  const src = { profile, weights: weightsStore.get(), days: daysStore.get(), runs: runsStore.get(), strength: strengthStore.get(), shieldFrom: shieldFromOf(settingsStore.get()) };
  const cur = ledgerStore.get();
  const next = closeLedger(src, cur, today);
  if (JSON.stringify(next) !== JSON.stringify(cur)) ledgerStore.set(next);
}

export interface Discipline {
  ledger: Record<DayKey, DayVerdict>;
  todayVerdict: DayVerdict;
  streak: ReturnType<typeof computeStreak>;
  yesterday: DayVerdict | null;
  src: Sources;
}

// Memo compartido: varias tarjetas del HUD usan la misma disciplina por render.
let memo: { k: readonly unknown[]; v: Discipline } | null = null;

export function disciplineOf(today: DayKey, src: Sources, ledger: Record<DayKey, DayVerdict>): Discipline {
  const k = [today, src.profile, src.weights, src.days, src.runs, src.strength, src.shieldFrom ?? null, ledger];
  if (memo && memo.k.length === k.length && k.every((x, i) => x === memo!.k[i])) return memo.v;
  const todayVerdict = evaluateDay(factsFor(today, src));
  const streak = computeStreak(ledger, today, todayVerdict, missionStartDay(src.profile));
  const yesterday = ledger[addDays(today, -1)] ?? null;
  const v = { ledger, todayVerdict, streak, yesterday, src };
  memo = { k, v };
  return v;
}

/** Disciplina en vivo: veredicto provisorio de hoy + racha. */
export function useDiscipline(today: DayKey = dayKey()): Discipline | null {
  const profile = useStore(profileStore);
  const weights = useStore(weightsStore);
  const days = useStore(daysStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const ledger = useStore(ledgerStore);
  const shieldFrom = shieldFromOf(useStore(settingsStore));
  if (!profile) return null;
  return disciplineOf(today, { profile, weights, days, runs, strength, shieldFrom }, ledger);
}
