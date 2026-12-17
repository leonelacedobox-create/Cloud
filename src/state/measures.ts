import { STORAGE_KEYS } from '@/config/app';
import { parseMeasures, upsertMeasures, type MeasureEntry, type MeasureValues } from '@/core/body/measures';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey, type DayKey } from '@/core/time/dates';

export const measuresStore = createPersistedStore<MeasureEntry[]>({
  key: STORAGE_KEYS.measures,
  version: 1,
  initial: [],
  parse: parseMeasures,
});

export const logMeasures = (values: MeasureValues, date: DayKey = dayKey(), ts = Date.now()) => measuresStore.set((l) => upsertMeasures(l, date, values, ts));
export const deleteMeasures = (date: DayKey) => measuresStore.set((l) => l.filter((e) => e.date !== date));
