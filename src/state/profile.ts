import { STORAGE_KEYS } from '@/config/app';
import { isBio, type Bio } from '@/core/mission/metabolism';
import { createPersistedStore } from '@/core/storage/persisted';

/** Perfil de misión del operador. */
export interface Profile {
  startWeight: number; // kg al iniciar la misión
  targetWeight: number; // kg objetivo
  startDate: string; // ISO datetime de inicio
  deadline: string; // 'YYYY-MM-DD' (fin del día local)
  createdAt: string; // ISO
  bio?: Bio; // desde 0.0.13
}

const isNum = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
const isStr = (v: unknown): v is string => typeof v === 'string' && v.length > 0;

export function parseProfile(d: unknown): Profile | null {
  if (typeof d !== 'object' || d === null) return null;
  const p = d as Record<string, unknown>;
  if (!isNum(p.startWeight) || !isNum(p.targetWeight)) return null;
  if (!isStr(p.startDate) || !isStr(p.deadline) || !isStr(p.createdAt)) return null;
  const out: Profile = {
    startWeight: p.startWeight,
    targetWeight: p.targetWeight,
    startDate: p.startDate,
    deadline: p.deadline,
    createdAt: p.createdAt,
  };
  if (isBio(p.bio)) out.bio = { ...p.bio };
  return out;
}

export const profileStore = createPersistedStore<Profile | null>({
  key: STORAGE_KEYS.profile,
  version: 2, // v2: biometría opcional
  initial: null,
  parse: (d) => parseProfile(d),
});

export const saveProfile = (p: Profile) => profileStore.set(p);
export const loadProfile = () => profileStore.get();
export const resetProfile = () => profileStore.reset();
export const updateProfile = (patch: Partial<Profile>) => profileStore.set((p) => (p ? { ...p, ...patch } : p));
