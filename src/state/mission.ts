import { redZone, type RedZone } from '@/core/mission/redZone';
import { computePlan, type DeficitPlan } from '@/core/mission/deficit';
import { missionMessage, type MessageBank, type SystemMessage } from '@/core/mission/messages';
import { deviationKg } from '@/core/mission/trajectory';
import { useStore } from '@/core/storage/persisted';
import { dayKey, daysBetween, endOfDay } from '@/core/time/dates';
import { bankOf, phrasesStore } from './phrases';
import { profileStore, type Profile } from './profile';
import { latestEntry, weightsStore, type WeightEntry } from './weights';

export interface MissionView {
  profile: Profile;
  currentKg: number;
  plan: DeficitPlan;
  deviationKg: number;
  accomplished: boolean;
  expired: boolean;
  message: SystemMessage;
  weights: readonly WeightEntry[];
  weighedToday: boolean;
}

/** Peso actual: último registro o el inicial. */
export function currentWeight(profile: Profile, weights: readonly WeightEntry[]): number {
  return latestEntry(weights)?.kg ?? profile.startWeight;
}

export function buildMission(profile: Profile, weights: readonly WeightEntry[], now: Date = new Date(), bank?: MessageBank): MissionView {
  const today = dayKey(now);
  const currentKg = currentWeight(profile, weights);
  const weighedToday = latestEntry(weights)?.date === today;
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
    weighedToday,
    daySeed: daysBetween('2000-01-01', today),
  }, bank);
  return { profile, currentKg, plan, deviationKg: dev, accomplished, expired, message, weights, weighedToday };
}

export function useMission(): MissionView | null {
  const profile = useStore(profileStore);
  const weights = useStore(weightsStore);
  const phrases = useStore(phrasesStore);
  if (!profile) return null;
  return buildMission(profile, weights, new Date(), bankOf(phrases));
}

/** Zona Roja del momento (peso real sobre la curva ideal). */
export function zoneOf(m: Pick<MissionView, 'deviationKg' | 'currentKg' | 'accomplished' | 'expired'>): RedZone {
  return redZone(m);
}
