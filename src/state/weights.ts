import { STORAGE_KEYS } from '@/config/app';
import { lastOnOrBefore } from '@/core/time/byDate';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey, isDayKey, type DayKey } from '@/core/time/dates';

export interface WeightEntry {
  date: DayKey;
  kg: number;
  ts: number; // momento del registro
}

function parseEntries(d: unknown): WeightEntry[] | null {
  if (!Array.isArray(d)) return null;
  const out: WeightEntry[] = [];
  for (const e of d) {
    const r = e as Partial<WeightEntry>;
    if (isDayKey(r?.date) && typeof r.kg === 'number' && Number.isFinite(r.kg) && typeof r.ts === 'number')
      out.push({ date: r.date, kg: r.kg, ts: r.ts });
  }
  return sortEntries(out);
}

export const sortEntries = (a: WeightEntry[]) => [...a].sort((x, y) => (x.date < y.date ? -1 : x.date > y.date ? 1 : 0));

export const weightsStore = createPersistedStore<WeightEntry[]>({
  key: STORAGE_KEYS.weights,
  version: 1,
  initial: [],
  parse: parseEntries,
});

/** Un registro por día: el último del día reemplaza al anterior. */
export function upsertEntry(list: WeightEntry[], kg: number, date: DayKey, ts: number): WeightEntry[] {
  return sortEntries([...list.filter((e) => e.date !== date), { date, kg, ts }]);
}

export const logWeight = (kg: number, date: DayKey = dayKey(), ts = Date.now()) =>
  weightsStore.set((l) => upsertEntry(l, kg, date, ts));

export const deleteWeight = (date: DayKey) => weightsStore.set((l) => l.filter((e) => e.date !== date));

export const latestEntry = (l: readonly WeightEntry[]): WeightEntry | null => l[l.length - 1] ?? null;

/** Peso registrado en (o antes de) esa fecha; `fallback` si no hay ninguno previo. */
export function weightAt(entries: readonly WeightEntry[], date: DayKey, fallback: number): number {
  return lastOnOrBefore(entries, date)?.kg ?? fallback;
}
