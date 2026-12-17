import type { RunTag } from '@/core/run/tags';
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
/** Marcar como revisada (el filtro de rutas sospechosas la deja en paz). */
export const markReviewed = (id: string) => runsStore.set((l) => l.map((r) => (r.id === id ? { ...r, reviewed: true } : r)));
/** Etiquetas de terreno/clima de una carrera guardada (vacío = sin etiquetas). */
export const setRunTags = (id: string, tags: RunTag[]) =>
  runsStore.set((l) =>
    l.map((r) => {
      if (r.id !== id) return r;
      const { tags: _old, ...rest } = r;
      return tags.length ? { ...rest, tags } : rest;
    }),
  );

/** Mínimo para que una sesión valga la pena guardar. */
export const MIN_SAVE_M = 50;
export const MIN_SAVE_MS = 60_000;
