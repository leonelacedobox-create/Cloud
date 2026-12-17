import { STORAGE_KEYS } from '@/config/app';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import { parseSet, setKcal, validSetAmount, type Exercise, type StrengthSet } from '@/core/strength/strength';
import { dayKey, type DayKey } from '@/core/time/dates';

export const strengthStore = createPersistedStore<StrengthSet[]>({
  key: STORAGE_KEYS.strength,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parseSet).filter((s): s is StrengthSet => s !== null) : null),
});

/** Registra una serie. Devuelve el id o null si la cantidad no es válida. */
export function logSet(ex: Exercise, amount: number, kg: number, date: DayKey = dayKey()): string | null {
  if (!validSetAmount(ex, amount)) return null;
  const id = uid();
  strengthStore.set((l) => [...l, { id, date, ts: Date.now(), ex, amount, kcal: Math.round(setKcal(ex, amount, kg) * 10) / 10 }]);
  return id;
}

export const deleteSet = (id: string) => strengthStore.set((l) => l.filter((s) => s.id !== id));
