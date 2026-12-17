import { STORAGE_KEYS } from '@/config/app';
import { parseRecord, type RunRecord } from '@/core/run/record';
import { createPersistedStore } from '@/core/storage/persisted';

/** Historial de carreras (más reciente al final). */
export const runsStore = createPersistedStore<RunRecord[]>({
  key: STORAGE_KEYS.runs,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parseRecord).filter((r): r is RunRecord => r !== null).sort((a, b) => a.startedAt - b.startedAt) : null),
});

export const saveRun = (r: RunRecord) => runsStore.set((l) => [...l.filter((x) => x.id !== r.id), r].sort((a, b) => a.startedAt - b.startedAt));
export const deleteRun = (id: string) => runsStore.set((l) => l.filter((x) => x.id !== id));
export const findRun = (id: string) => runsStore.get().find((r) => r.id === id) ?? null;

/** Mínimo para que una sesión valga la pena guardar. */
export const MIN_SAVE_M = 50;
export const MIN_SAVE_MS = 60_000;
