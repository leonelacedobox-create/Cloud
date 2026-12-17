import { APP_NAME, APP_VERSION, STORAGE_KEYS } from '@/config/app';
import { buildBackup, type Backup } from '@/core/backup/backup';
import { applyReplace, countsOf, MAX_BACKUP_BYTES, parseBackup, planImport, type ImportCounts, type ImportPlan, type StoreTarget } from '@/core/backup/restore';
import { updateAllowed } from '@/core/pwa/update';
import { getLocalStorage } from '@/core/storage/localStore';
import { flushAllStores, type PersistedStore } from '@/core/storage/persisted';
import { vaultDel, vaultGet, vaultPut } from '@/core/storage/vault';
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

/** Aviso que sobrevive a la recarga posterior a importar o deshacer. */
const DONE_KEY = 'dos:imported';
/** Copia de lo que había antes de importar (en la bóveda IndexedDB). */
export const PRE_IMPORT = 'pre-import';

export interface Snapshot {
  at: string;
  backup: Backup;
}

export type ApplyOutcome = { ok: true } | { ok: false; error: string };
export type Done = { kind: 'import' | 'undo'; counts: ImportCounts };

function replaceAndReload(b: Backup, plan: ImportPlan, done: Done, reload: () => void): ApplyOutcome {
  const storage = getLocalStorage();
  if (!storage) return { ok: false, error: 'Almacenamiento no disponible.' };
  flushAllStores();
  const res = applyReplace(storage, b, plan);
  if (!res.ok) return res;
  // Releer de disco cancela escrituras pendientes: nada pisa lo importado antes de recargar.
  Object.values(STORES).forEach((s) => s.reload());
  try {
    sessionStorage.setItem(DONE_KEY, JSON.stringify(done));
  } catch {
    /* sin aviso, no es grave */
  }
  reload();
  return { ok: true };
}

const reloadPage = () => location.reload();
const RUN_BLOCK = { ok: false, error: 'Terminá la carrera antes de importar.' } as const;

/**
 * Reemplaza todo por el respaldo y recarga la app. Nunca durante una carrera.
 * Antes guarda una copia de lo actual en la bóveda para poder deshacer; si hay una misión
 * en curso y la copia no se puede guardar, no se importa.
 */
export async function applyBackup(b: Backup, plan: ImportPlan, reload: () => void = reloadPage): Promise<ApplyOutcome> {
  if (!updateAllowed(runStore.get().status)) return RUN_BLOCK;
  const storage = getLocalStorage();
  if (!storage) return { ok: false, error: 'Almacenamiento no disponible.' };
  flushAllStores();
  const now = new Date();
  const snap: Snapshot = { at: now.toISOString(), backup: buildBackup(storage, STORAGE_KEYS, { app: APP_NAME, version: APP_VERSION, now }) };
  const saved = await vaultPut(PRE_IMPORT, snap);
  if (!saved && profileStore.get() !== null) {
    return { ok: false, error: 'No se pudo guardar una copia de lo actual para deshacer. Exportá un respaldo primero.' };
  }
  return replaceAndReload(b, plan, { kind: 'import', counts: plan.counts }, reload);
}

/** Metadatos de la copia previa a la última importación (null si no hay). */
export async function preImportInfo(): Promise<{ at: string; counts: ImportCounts; empty: boolean } | null> {
  const s = await vaultGet<Snapshot>(PRE_IMPORT);
  if (!s?.backup || typeof s.at !== 'string') return null;
  const plan = planImport(s.backup, importTargets(), { requireProfile: false });
  return { at: s.at, counts: plan.counts, empty: !('profile' in s.backup.keys) };
}

/** Vuelve exactamente a lo que había antes de la última importación. */
export async function undoImport(reload: () => void = reloadPage): Promise<ApplyOutcome> {
  if (!updateAllowed(runStore.get().status)) return RUN_BLOCK;
  const s = await vaultGet<Snapshot>(PRE_IMPORT);
  if (!s?.backup) return { ok: false, error: 'No hay copia para deshacer.' };
  const plan = planImport(s.backup, importTargets(), { requireProfile: false });
  if (!plan.ok) return { ok: false, error: plan.blockers[0] ?? 'La copia está dañada.' };
  await vaultDel(PRE_IMPORT);
  return replaceAndReload(s.backup, plan, { kind: 'undo', counts: plan.counts }, reload);
}

export const discardPreImport = () => vaultDel(PRE_IMPORT);

/** Si la carga anterior fue una importación o un deshacer, devuelve qué pasó (una sola vez). */
export function consumeImported(): Done | null {
  try {
    const raw = sessionStorage.getItem(DONE_KEY);
    if (!raw) return null;
    sessionStorage.removeItem(DONE_KEY);
    const d = JSON.parse(raw) as Partial<Done>;
    return d && (d.kind === 'import' || d.kind === 'undo') && d.counts ? (d as Done) : null;
  } catch {
    return null;
  }
}
