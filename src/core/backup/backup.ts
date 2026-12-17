import type { StorageLike } from '@/core/storage/localStore';
import { daysBetween, type DayKey } from '@/core/time/dates';

export const BACKUP_FORMAT = 'deficit-os-backup';
export const BACKUP_SCHEMA = 1;

/** Claves que no se respaldan: estado efímero del dispositivo. */
export const BACKUP_EXCLUDE = ['boot', 'activeRun', 'activeRoutine'] as const;

export interface Backup {
  format: typeof BACKUP_FORMAT;
  schema: number;
  app: string;
  version: string;
  /** campaña de la app que lo exportó (sin el campo: campaña 1, cuando el contador no se reiniciaba) */
  campaign?: number;
  exportedAt: string;
  /** clave sin prefijo → sobre persistido { v, data } tal cual está en localStorage */
  keys: Record<string, unknown>;
}

/** Arma el respaldo leyendo las claves conocidas del almacenamiento. */
export function buildBackup(storage: StorageLike, keys: Readonly<Record<string, string>>, meta: { app: string; version: string; campaign?: number; now: Date }): Backup {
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
  return {
    format: BACKUP_FORMAT,
    schema: BACKUP_SCHEMA,
    app: meta.app,
    version: meta.version,
    ...(meta.campaign ? { campaign: meta.campaign } : {}),
    exportedAt: meta.now.toISOString(),
    keys: out,
  };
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

/** Días sin exportar a partir de los cuales el respaldo está vencido. */
export const BACKUP_STALE_DAYS = 7;

/**
 * Semanas vencidas sin respaldo: 0 al día, 1 con 7+ días, 2 con 14+…
 * Si nunca se exportó, cuenta desde el inicio de la misión (el día 1 no se reta a nadie).
 */
export function backupDebtWeeks(lastDay: DayKey | null, since: DayKey, today: DayKey): number {
  return Math.max(0, Math.floor(daysBetween(lastDay ?? since, today) / BACKUP_STALE_DAYS));
}
