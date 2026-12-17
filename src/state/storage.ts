import { STORAGE_PREFIX } from '@/config/app';
import { KEY_LABEL } from '@/core/backup/restore';
import { updateAllowed } from '@/core/pwa/update';
import { compactable, compactRuns } from '@/core/run/compact';
import { storageLevel, type StorageLevel } from '@/core/storage/budget';
import { dayKey } from '@/core/time/dates';
import { runStore } from './run';
import { runsStore } from './runs';

export interface StorageUsage {
  total: number; // bytes (caracteres × 2)
  level: StorageLevel;
  parts: { name: string; label: string; bytes: number }[]; // de mayor a menor
}

type Enumerable = Pick<Storage, 'length' | 'key' | 'getItem'>;
const browserStorage = (): Enumerable | null => {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
};

/** Cuánto ocupa cada store de la app en localStorage. */
export function storageUsage(storage: Enumerable | null = browserStorage()): StorageUsage {
  const parts: StorageUsage['parts'] = [];
  let total = 0;
  if (storage) {
    for (let i = 0; i < storage.length; i++) {
      const k = storage.key(i);
      if (!k?.startsWith(STORAGE_PREFIX)) continue;
      const bytes = (k.length + (storage.getItem(k)?.length ?? 0)) * 2;
      total += bytes;
      const name = k.slice(STORAGE_PREFIX.length);
      parts.push({ name, label: KEY_LABEL[name] ?? name, bytes });
    }
  }
  parts.sort((a, b) => b.bytes - a.bytes);
  return { total, level: storageLevel(total), parts };
}

export const compactCandidates = (today = dayKey()) => compactable(runsStore.get(), today).length;

export type CompactOutcome = { ok: true; touched: number; savedBytes: number } | { ok: false; error: string };

/** Simplifica a 10 m las rutas de más de 6 meses y guarda en el acto. Nunca durante una carrera. */
export function compactOldRuns(today = dayKey()): CompactOutcome {
  if (!updateAllowed(runStore.get().status)) return { ok: false, error: 'Terminá la carrera antes de compactar.' };
  const r = compactRuns(runsStore.get(), today);
  if (r.touched === 0) return { ok: true, touched: 0, savedBytes: 0 };
  runsStore.set(r.runs);
  runsStore.flush();
  const err = runsStore.lastError();
  if (err) return { ok: false, error: 'No se pudo guardar: el almacenamiento sigue lleno. Exportá un respaldo.' };
  return { ok: true, touched: r.touched, savedBytes: r.savedChars * 2 };
}
