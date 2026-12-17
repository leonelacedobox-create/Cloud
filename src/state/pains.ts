import { useMemo } from 'react';
import { STORAGE_KEYS } from '@/config/app';
import { activeZones, MIDLINE, NOTE_MAX, parsePain, type PainEntry, type PainZone, type Side, type ZoneStatus } from '@/core/body/pain';
import { uid } from '@/core/id';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { dayKey, type DayKey } from '@/core/time/dates';

/** Molestias y dolores registrados. */
export const painsStore = createPersistedStore<PainEntry[]>({
  key: STORAGE_KEYS.pains,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parsePain).filter((x): x is PainEntry => x !== null) : null),
});

export function logPain(o: { zone: PainZone; side?: Side; level: number; note?: string }, ts = Date.now()): PainEntry | null {
  const level = Math.round(o.level);
  if (!(level >= 0 && level <= 10)) return null;
  const e: PainEntry = {
    id: uid(),
    ts,
    date: dayKey(new Date(ts)),
    zone: o.zone,
    level,
    ...(o.side && !MIDLINE.has(o.zone) ? { side: o.side } : {}),
    ...(o.note?.trim() ? { note: o.note.trim().slice(0, NOTE_MAX) } : {}),
  };
  painsStore.set((l) => [...l, e]);
  return e;
}

export const deletePain = (id: string) => painsStore.set((l) => l.filter((e) => e.id !== id));

export function usePainZones(today: DayKey = dayKey()): ZoneStatus[] {
  const list = useStore(painsStore);
  return useMemo(() => activeZones(list, today), [list, today]);
}
