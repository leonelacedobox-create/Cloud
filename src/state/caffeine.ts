import { STORAGE_KEYS } from '@/config/app';
import { activeMg, bedTs, cutoffTs, dayMg, doseWarning, parseDose, MAX_DOSE_MG, type Dose } from '@/core/body/caffeine';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { settingsStore } from './settings';

/** Tomas de cafeína y estimulantes. */
export const caffeineStore = createPersistedStore<Dose[]>({
  key: STORAGE_KEYS.caffeine,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parseDose).filter((x): x is Dose => x !== null) : null),
});

/** Carga una toma y devuelve el aviso que corresponda (o null). */
export function logDose(mg: number, label: string, stim = false, ts = Date.now()): { dose: Dose; warning: string | null } | null {
  const v = Math.round(mg);
  if (!(v > 0) || v > MAX_DOSE_MG) return null;
  const date = dayKey(new Date(ts));
  const list = caffeineStore.get();
  const before = dayMg(list, date);
  const dose: Dose = { id: uid(), ts, date, mg: v, label, ...(stim ? { stim: true } : {}) };
  const next = [...list, dose];
  caffeineStore.set(next);
  const bedAt = settingsStore.get().bedAt;
  const bedMg = activeMg(next, bedTs(date, bedAt));
  return { dose, warning: doseWarning({ mg: v, ts, dayTotalBefore: before, bedMg, afterCutoff: ts >= cutoffTs(date, bedAt, v) }) };
}

export const deleteDose = (id: string) => caffeineStore.set((l) => l.filter((d) => d.id !== id));
