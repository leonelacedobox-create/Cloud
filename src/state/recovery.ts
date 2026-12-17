import { useMemo } from 'react';
import { waterGoalMl } from '@/core/discipline/checklist';
import { sleepWeek } from '@/core/body/sleep';
import { useStore } from '@/core/storage/persisted';
import { dayKey, type DayKey } from '@/core/time/dates';
import { recoveryCredited, recoveryHasQuota, recoveryJustified, recoveryProtocol, RECOVERY_MOVE_MIN, type RecoveryProtocol } from '@/core/training/recovery';
import { daysStore, getDay, setRecovery } from './days';
import { activityOn } from './exercise';
import { useLoadStatus } from './load';
import { useMission } from './mission';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { workoutsStore } from './workouts';
import { usePainZones } from './pains';

export interface RecoveryView {
  active: boolean;
  why: string | null;
  justified: { ok: boolean; why: string };
  quota: boolean;
  protocol: RecoveryProtocol;
  credited: boolean;
  water: number;
  waterGoal: number;
  steps: number;
  lightMin: number;
  moveMin: number;
}

/** Todo lo del día de recuperación de hoy, en un solo lugar. */
export function useRecoveryView(today: DayKey = dayKey()): RecoveryView {
  const days = useStore(daysStore);
  const workouts = useStore(workoutsStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const load = useLoadStatus(today);
  const kg = useMission()?.currentKg ?? 80;
  const worst = usePainZones(today)[0];
  const painLevel = worst?.level ?? 0;
  const painName = worst?.name ?? '';
  return useMemo(() => {
    const log = getDay(days, today);
    const debt = sleepWeek((d) => ({ h: getDay(days, d).sleepH }), today).debtH;
    const justified = recoveryJustified({ level: load.level, noRest: load.noRest, sleepDebtH: debt, pain: painLevel ? { level: painLevel, name: painName } : null });
    const quota = recoveryHasQuota((d) => !!getDay(days, d).recovery, today);
    const km = activityOn(today, runs, strength, workouts).km;
    const waterGoal = waterGoalMl(kg);
    const protocol = recoveryProtocol({ day: today, waterMl: log.waterMl, waterGoalMl: waterGoal, steps: log.steps ?? 0, workouts, kmRun: km });
    const lightMin = Math.round(
      workouts.filter((w) => w.date === today && (w.kind === 'activeRest' || w.kind === 'cooldown' || w.kind === 'warmup')).reduce((a, w) => a + w.totalS / 60, 0),
    );
    return {
      active: !!log.recovery,
      why: log.recovery?.why ?? null,
      justified,
      quota,
      protocol,
      credited: recoveryCredited({ marked: !!log.recovery, quota, protocol }),
      water: log.waterMl,
      waterGoal,
      steps: log.steps ?? 0,
      lightMin,
      moveMin: RECOVERY_MOVE_MIN,
    };
  }, [days, workouts, runs, strength, load.level, load.noRest, kg, today, painLevel, painName]);
}

/** Declara hoy día de recuperación (sólo si hay algo que recuperar y queda cupo). */
export function activateRecovery(v: Pick<RecoveryView, 'justified' | 'quota'>, today: DayKey = dayKey(), now = Date.now()): boolean {
  if (!v.justified.ok || !v.quota) return false;
  setRecovery({ at: now, why: v.justified.why }, today);
  return true;
}

export const cancelRecovery = (today: DayKey = dayKey()) => setRecovery(null, today);
