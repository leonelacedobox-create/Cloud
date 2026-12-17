import type { Backup } from '@/core/backup/backup';
import { applyReplace, countsOf, MAX_BACKUP_BYTES, parseBackup, planImport, type ImportCounts, type ImportPlan, type StoreTarget } from '@/core/backup/restore';
import { updateAllowed } from '@/core/pwa/update';
import { getLocalStorage } from '@/core/storage/localStore';
import { flushAllStores, type PersistedStore } from '@/core/storage/persisted';
import { cravingsStore } from './cravings';
import { daysStore } from './days';
import { eventsStore } from './events';
import { shortcutsStore } from './foods';
import { ledgerStore } from './ledger';
import { photosStore } from './photos';
import { profileStore } from './profile';
import { runStore } from './run';
import { runsStore } from './runs';
import { settingsStore } from './settings';
import { strengthStore } from './strength';
import { uiStore } from './ui';
import { weightsStore } from './weights';

/** Todos los stores que entran en un respaldo, explícitos (no depende de qué módulos ya se cargaron). */
const STORES: Record<string, PersistedStore<unknown>> = {
  profile: profileStore,
  weights: weightsStore,
  runs: runsStore,
  days: daysStore,
  photos: photosStore,
  settings: settingsStore,
  ui: uiStore,
  ledger: ledgerStore,
  foods: shortcutsStore,
  strength: strengthStore,
  cravings: cravingsStore,
  events: eventsStore,
} as Record<string, PersistedStore<unknown>>;

export function importTargets(): StoreTarget[] {
  return Object.entries(STORES).map(([name, s]) => ({ name, key: s.key, validate: (e) => s.validate(e) }));
}

/** Lo que hay hoy en el teléfono, contado igual que el respaldo. */
export const currentCounts = (): ImportCounts => countsOf((n) => STORES[n]?.get());

export type Inspection = { ok: true; backup: Backup; plan: ImportPlan; fileName: string } | { ok: false; error: string; fileName: string };

/** Lee el archivo elegido y arma el plan, sin tocar nada. */
export async function inspectBackupFile(file: File): Promise<Inspection> {
  const fileName = file.name;
  if (file.size > MAX_BACKUP_BYTES) return { ok: false, error: 'Archivo demasiado grande para ser un respaldo.', fileName };
  let text: string;
  try {
    text = await file.text();
  } catch {
    return { ok: false, error: 'No se pudo leer el archivo.', fileName };
  }
  const r = parseBackup(text);
  if (!r.ok) return { ...r, fileName };
  return { ok: true, backup: r.backup, plan: planImport(r.backup, importTargets()), fileName };
}

/** Aviso que sobrevive a la recarga posterior a importar. */
const DONE_KEY = 'dos:imported';

export type ApplyOutcome = { ok: true } | { ok: false; error: string };

/** Reemplaza todo por el respaldo y recarga la app. Nunca durante una carrera. */
export function applyBackup(b: Backup, plan: ImportPlan, reload: () => void = () => location.reload()): ApplyOutcome {
  if (!updateAllowed(runStore.get().status)) return { ok: false, error: 'Terminá la carrera antes de importar.' };
  const storage = getLocalStorage();
  if (!storage) return { ok: false, error: 'Almacenamiento no disponible.' };
  flushAllStores();
  const res = applyReplace(storage, b, plan);
  if (!res.ok) return res;
  // Releer de disco cancela escrituras pendientes: nada pisa lo importado antes de recargar.
  Object.values(STORES).forEach((s) => s.reload());
  try {
    sessionStorage.setItem(DONE_KEY, JSON.stringify(plan.counts));
  } catch {
    /* sin aviso, no es grave */
  }
  reload();
  return { ok: true };
}

/** Si la carga anterior fue una importación, devuelve qué se cargó (una sola vez). */
export function consumeImported(): ImportCounts | null {
  try {
    const raw = sessionStorage.getItem(DONE_KEY);
    if (!raw) return null;
    sessionStorage.removeItem(DONE_KEY);
    return JSON.parse(raw) as ImportCounts;
  } catch {
    return null;
  }
}
