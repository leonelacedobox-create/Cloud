import { computePlan, type DeficitPlan } from '@/core/mission/deficit';
import { missionMessage, type SystemMessage } from '@/core/mission/messages';
import { deviationKg } from '@/core/mission/trajectory';
import { useStore } from '@/core/storage/persisted';
import { dayKey, daysBetween, endOfDay } from '@/core/time/dates';
import { profileStore, type Profile } from './profile';

export interface MissionView {
  profile: Profile;
  currentKg: number;
  plan: DeficitPlan;
  deviationKg: number;
  accomplished: boolean;
  expired: boolean;
  message: SystemMessage;
}

/** Peso actual: último registro (cuando exista el log) o el inicial. */
export function currentWeight(profile: Profile): number {
  return profile.startWeight;
}

export function buildMission(profile: Profile, now: Date = new Date()): MissionView {
  const today = dayKey(now);
  const currentKg = currentWeight(profile);
  const plan = computePlan(currentKg, profile.targetWeight, profile.deadline, today);
  const dev = deviationKg(profile, currentKg, now);
  const accomplished = currentKg <= profile.targetWeight;
  const expired = now.getTime() > endOfDay(profile.deadline).getTime();
  const message = missionMessage({
    accomplished,
    expired,
    severity: plan.severity,
    deviationKg: dev,
    remainingKg: Math.max(0, currentKg - profile.targetWeight),
    currentKg,
    weighedToday: null,
    daySeed: daysBetween('2000-01-01', today),
  });
  return { profile, currentKg, plan, deviationKg: dev, accomplished, expired, message };
}

export function useMission(): MissionView | null {
  const profile = useStore(profileStore);
  if (!profile) return null;
  return buildMission(profile);
}
