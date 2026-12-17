import { computePlan } from '@/core/mission/deficit';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { profileStore, type Profile } from './profile';

export interface MissionView {
  profile: Profile;
  currentKg: number;
  plan: ReturnType<typeof computePlan>;
}

/** Peso actual: último registro (cuando exista el log) o el inicial. */
export function currentWeight(profile: Profile): number {
  return profile.startWeight;
}

export function useMission(): MissionView | null {
  const profile = useStore(profileStore);
  if (!profile) return null;
  const currentKg = currentWeight(profile);
  return { profile, currentKg, plan: computePlan(currentKg, profile.targetWeight, profile.deadline, dayKey()) };
}
