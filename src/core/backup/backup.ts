import type { StorageLike } from '@/core/storage/localStore';

export const BACKUP_FORMAT = 'deficit-os-backup';
export const BACKUP_SCHEMA = 1;

/** Claves que no se respaldan: estado efímero del dispositivo. */
export const BACKUP_EXCLUDE = ['boot', 'activeRun'] as const;

export interface Backup {
  format: typeof BACKUP_FORMAT;
  schema: number;
  app: string;
  version: string;
  exportedAt: string;
  /** clave sin prefijo → sobre persistido { v, data } tal cual está en localStorage */
  keys: Record<string, unknown>;
}

/** Arma el respaldo leyendo las claves conocidas del almacenamiento. */
export function buildBackup(storage: StorageLike, keys: Readonly<Record<string, string>>, meta: { app: string; version: string; now: Date }): Backup {
  const out: Record<string, unknown> = {};
  for (const [name, key] of Object.entries(keys)) {
    if ((BACKUP_EXCLUDE as readonly string[]).includes(name)) continue;
    const raw = storage.getItem(key);
    if (raw === null) continue;
    try {
      out[name] = JSON.parse(raw);
    } catch {
      // clave corrupta: se omite (no rompe el respaldo entero)
    }
  }
  return { format: BACKUP_FORMAT, schema: BACKUP_SCHEMA, app: meta.app, version: meta.version, exportedAt: meta.now.toISOString(), keys: out };
}

export const backupFilename = (day: string) => `deficit-os-respaldo-${day}.json`;

/** Resumen legible para la UI. */
export function backupSummary(b: Backup) {
  const data = (k: string) => (b.keys[k] as { data?: unknown } | undefined)?.data;
  const len = (v: unknown) => (Array.isArray(v) ? v.length : v && typeof v === 'object' ? Object.keys(v).length : 0);
  return {
    keys: Object.keys(b.keys).length,
    weights: len(data('weights')),
    runs: len(data('runs')),
    days: len(data('days')),
    strength: len(data('strength')),
  };
}
