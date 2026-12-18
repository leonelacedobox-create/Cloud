import { APP_CAMPAIGN, APP_NAME, APP_VERSION, STORAGE_KEYS, STORAGE_PREFIX } from '@/config/app';
import { mergeCampaigns, type CampaignLog } from '@/core/campaign/campaign';
import { autoDay, autoKey, autoPlan, isAutoKey, isSosKey, isWeekly, SOS_PREFIX, sosKey, sosRemove } from '@/core/backup/auto';
import { createStore } from '@/core/store/store';
import { simActive } from './simFlag';
import { buildBackup, checkSum, type Backup } from '@/core/backup/backup';
import { itemsMismatch } from '@/core/backup/contents';
import { mergeById, mergeCravings, mergeDays, mergePhotos, mergePhrases, mergeRecord, mergeWeights } from '@/core/backup/merge';
import type { CravingState } from '@/core/discipline/craving';
import type { RunRecord } from '@/core/run/record';
import type { PhrasesState } from '@/core/phrases/phrases';
import type { StrengthSet } from '@/core/strength/strength';
import { applyReplace, countsOf, MAX_BACKUP_BYTES, parseBackup, planImport, type ImportCounts, type ImportPlan, type StoreTarget } from '@/core/backup/restore';
import { updateAllowed } from '@/core/pwa/update';
import { getLocalStorage, type StorageLike } from '@/core/storage/localStore';
import { flushAllStores, resetAllStores, type PersistedStore } from '@/core/storage/persisted';
import { vaultAvailable, vaultDel, vaultGet, vaultKeys, vaultPut } from '@/core/storage/vault';
import { dayKey, fmtDay } from '@/core/time/dates';
import { campaignStore } from './campaign';
import { measuresStore } from './measures';
import type { MeasureEntry } from '@/core/body/measures';
import { cravingsStore } from './cravings';
import { daysStore, type DaysState } from './days';
import { eventsStore } from './events';
import { shortcutsStore, type Shortcut } from './foods';
import { ledgerStore } from './ledger';
import { photosStore, type PhotoState } from './photos';
import { phrasesStore } from './phrases';
import { profileStore } from './profile';
import { runStore } from './run';
import { runsStore } from './runs';
import { settingsStore } from './settings';
import { strengthStore } from './strength';
import { workoutsStore } from './workouts';
import { caffeineStore } from './caffeine';
import { painsStore } from './pains';
import { galleryStore } from './gallery';
import { evacStore, mergeEvac, type EvacState } from '@/modules/evacuation/storageAdapter';
import { thinGallery, type GalleryPhoto } from '@/core/body/gallery';
import type { PainEntry } from '@/core/body/pain';
import type { Dose } from '@/core/body/caffeine';
import { planStore } from './plan';
import type { Workout } from '@/core/training/workout';
import { uiStore } from './ui';
import { weightsStore, type WeightEntry } from './weights';

/** Todos los stores que entran en un respaldo, explícitos (no depende de qué módulos ya se cargaron). */
export const STORES: Record<string, PersistedStore<unknown>> = {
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
  phrases: phrasesStore,
  campaign: campaignStore,
  measures: measuresStore,
  workouts: workoutsStore,
  plan: planStore,
  caffeine: caffeineStore,
  pains: painsStore,
  gallery: galleryStore,
  evac: evacStore,
} as Record<string, PersistedStore<unknown>>;

export function importTargets(): StoreTarget[] {
  return Object.entries(STORES).map(([name, s]) => ({ name, key: s.key, validate: (e) => s.validate(e) }));
}

type Merger = (cur: unknown, inc: unknown) => unknown;
/** Cómo se combina cada historial. Lo que no está acá (perfil, ajustes, interfaz, avisos) queda el del teléfono. */
const MERGERS: Record<string, Merger> = {
  weights: (a, b) => mergeWeights(a as WeightEntry[], b as WeightEntry[]),
  runs: (a, b) => mergeById(a as RunRecord[], b as RunRecord[], (x, y) => x.startedAt - y.startedAt),
  days: (a, b) => mergeDays(a as DaysState, b as DaysState),
  strength: (a, b) => mergeById(a as StrengthSet[], b as StrengthSet[], (x, y) => x.ts - y.ts),
  foods: (a, b) => mergeById(a as Shortcut[], b as Shortcut[]),
  cravings: (a, b) => mergeCravings(a as CravingState, b as CravingState),
  ledger: (a, b) => mergeRecord(a as Record<string, unknown>, b as Record<string, unknown>),
  photos: (a, b) => mergePhotos(a as PhotoState, b as PhotoState),
  phrases: (a, b) => mergePhrases(a as PhrasesState, b as PhrasesState),
  campaign: (a, b) => mergeCampaigns(a as CampaignLog, b as CampaignLog),
  measures: (a, b) => mergeWeights(a as MeasureEntry[], b as MeasureEntry[]),
  workouts: (a, b) => mergeById(a as Workout[], b as Workout[], (x, y) => x.ts - y.ts),
  caffeine: (a, b) => mergeById(a as Dose[], b as Dose[], (x, y) => x.ts - y.ts),
  pains: (a, b) => mergeById(a as PainEntry[], b as PainEntry[], (x, y) => x.ts - y.ts),
  // una por día (la más nueva) y el mismo tope que en el teléfono
  evac: (a, b) => mergeEvac(a as EvacState, b as EvacState),
  gallery: (a, b) => thinGallery(onePerDay(mergeById(a as GalleryPhoto[], b as GalleryPhoto[], (x, y) => x.ts - y.ts))),
};

const onePerDay = (l: GalleryPhoto[]) => [...new Map(l.map((p) => [p.date, p] as const)).values()];

/** Combinar solo tiene sentido sobre una misión existente. */
export const canMerge = () => profileStore.get() !== null;

/** El respaldo que resulta de combinar: historial unido, el resto como está en el teléfono. */
export function mergedBackup(b: Backup, plan: ImportPlan): { backup: Backup; plan: ImportPlan } {
  const keys: Record<string, unknown> = {};
  for (const [name, s] of Object.entries(STORES)) {
    const inc = plan.entries.find((e) => e.name === name && e.status === 'ok')?.value;
    const cur = s.get();
    const m = MERGERS[name];
    keys[name] = { v: s.version, data: m && inc !== undefined ? m(cur, inc) : cur };
  }
  // la huella y los conteos eran del archivo, no de la mezcla
  const { sum: _sum, items: _items, ...head } = b;
  const merged: Backup = { ...head, keys };
  return { backup: merged, plan: planImport(merged, importTargets(), { requireProfile: false }) };
}

/** Quién lee el respaldo y cuándo: para avisar de una app más nueva o un reloj adelantado. */
const readerOpts = () => ({ app: { version: APP_VERSION, campaign: APP_CAMPAIGN }, now: new Date() });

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
  return { ok: true, backup: r.backup, plan: planImport(r.backup, importTargets(), readerOpts()), fileName };
}

/** Aviso que sobrevive a la recarga posterior a importar o deshacer. */
const DONE_KEY = 'dos:imported';
/** Copia de lo que había antes de importar (en la bóveda IndexedDB). */
const PRE_IMPORT = 'pre-import';

export interface Snapshot {
  at: string;
  backup: Backup;
}

export type ApplyOutcome = { ok: true } | { ok: false; error: string };
type Done = { kind: 'import' | 'merge' | 'undo' | 'sim-on' | 'sim-off'; counts: ImportCounts };
const DONE_KINDS: readonly Done['kind'][] = ['import', 'merge', 'undo', 'sim-on', 'sim-off'];

/**
 * Reemplaza todo por `b` y recarga. `between` corre después de escribir y antes de recargar (marcas que tienen que
 * quedar en la misma operación, como la de simulación).
 */
export function replaceAndReload(b: Backup, plan: ImportPlan, done: Done, reload: () => void, between?: (s: StorageLike) => void): ApplyOutcome {
  const storage = getLocalStorage();
  if (!storage) return { ok: false, error: 'Almacenamiento no disponible.' };
  flushAllStores();
  const res = applyReplace(storage, b, plan);
  if (!res.ok) return res;
  between?.(storage);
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

export const reloadPage = () => location.reload();

/**
 * De dónde sale un respaldo: localStorage, salvo los stores cuya última escritura falló (cuota llena), que salen de
 * memoria: ahí está lo último. Sin esto, «exportá un respaldo» perdía justo lo que no se había podido guardar.
 * (No todo desde memoria: un store con datos de una versión futura tiene en memoria el valor inicial.)
 */
export function backupSource(base: StorageLike, stores: readonly Pick<PersistedStore<unknown>, 'key' | 'lastError' | 'serialize'>[] = Object.values(STORES)): StorageLike {
  const failed = new Map(stores.filter((s) => s.lastError()).map((s) => [s.key, s] as const));
  if (failed.size === 0) return base;
  return { getItem: (k) => failed.get(k)?.serialize() ?? base.getItem(k), setItem: (k, v) => base.setItem(k, v), removeItem: (k) => base.removeItem(k) };
}

/** Una clave ilegible en disco sale de lo que el store tiene en memoria. */
const fromMemory = (name: string) => STORES[name]?.serialize() ?? null;
const meta = (now: Date) => ({ app: APP_NAME, version: APP_VERSION, campaign: APP_CAMPAIGN, now, fallback: fromMemory, sim: simActive() });

/** Respaldo completo de lo que hay ahora (incluido lo que no entró en disco). */
export function currentBackup(now = new Date()): Backup | null {
  const storage = getLocalStorage();
  if (!storage) return null;
  flushAllStores();
  return buildBackup(backupSource(storage), STORAGE_KEYS, meta(now));
}

export function snapshotNow(storage: StorageLike): Snapshot {
  flushAllStores();
  const now = new Date();
  return { at: now.toISOString(), backup: buildBackup(backupSource(storage), STORAGE_KEYS, meta(now)) };
}

export type ExportCheck = { ok: true } | { ok: false; problems: string[] };

/**
 * Relee el .json recién armado como lo haría «Importar»: si no se podría restaurar, se avisa al exportar
 * (no el día que se necesita).
 */
export function verifyExport(json: string): ExportCheck {
  const r = parseBackup(json);
  if (!r.ok) return { ok: false, problems: [r.error] };
  const problems = [...planImport(r.backup, importTargets()).blockers];
  if (checkSum(r.backup) !== 'ok') problems.push('La huella no coincide con el contenido.');
  const short = itemsMismatch(r.backup);
  if (short.length) problems.push(`Conteo distinto en: ${short.join(', ')}.`);
  return problems.length ? { ok: false, problems } : { ok: true };
}
const RUN_BLOCK = { ok: false, error: 'Terminá la carrera antes de importar.' } as const;
const SIM_BLOCK = { ok: false, error: 'Estás en modo simulación: salí antes de importar (lo importado se perdería al salir).' } as const;

/**
 * Reemplaza todo por el respaldo y recarga la app. Nunca durante una carrera.
 * Antes guarda una copia de lo actual en la bóveda para poder deshacer; si hay una misión
 * en curso y la copia no se puede guardar, no se importa.
 */
export async function applyBackup(b: Backup, plan: ImportPlan, o: { kind?: 'import' | 'merge'; reload?: () => void } = {}): Promise<ApplyOutcome> {
  if (!updateAllowed(runStore.get().status)) return RUN_BLOCK;
  if (simActive()) return SIM_BLOCK;
  const storage = getLocalStorage();
  if (!storage) return { ok: false, error: 'Almacenamiento no disponible.' };
  const saved = await vaultPut(PRE_IMPORT, snapshotNow(storage));
  if (!saved && profileStore.get() !== null) {
    return { ok: false, error: 'No se pudo guardar una copia de lo actual para deshacer. Exportá un respaldo primero.' };
  }
  return replaceAndReload(b, plan, { kind: o.kind ?? 'import', counts: plan.counts }, o.reload ?? reloadPage);
}

/** Guarda lo actual como punto para deshacer (mismo lugar que la copia previa a importar). */
export async function saveUndoPoint(): Promise<boolean> {
  const storage = getLocalStorage();
  return !!storage && (await vaultPut(PRE_IMPORT, snapshotNow(storage)));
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
  if (simActive()) return SIM_BLOCK;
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
    return d && d.kind && DONE_KINDS.includes(d.kind) && d.counts ? (d as Done) : null;
  } catch {
    return null;
  }
}

/** Sube cada vez que cambian las copias de la bóveda (para refrescar la lista en pantalla). */
export const vaultTick = createStore(0);
const bump = () => vaultTick.set((n) => n + 1);

/**
 * Copia automática del día en la bóveda (la primera vez que se abre la app cada día, o al cambiar el día con la app
 * abierta) y rotación. `force` pisa la de hoy con lo actual («Guardar copia ahora»).
 * Protege contra errores propios o datos rotos, no contra perder el teléfono.
 */
export async function autoSnapshot(today: string = dayKey(), o: { force?: boolean } = {}): Promise<string | null> {
  // en simulación las copias serían de datos de prueba y rotarían afuera a las reales
  if (profileStore.get() === null || !updateAllowed(runStore.get().status) || simActive()) return null;
  const storage = getLocalStorage();
  if (!storage) return null;
  const keys = await vaultKeys();
  const plan = autoPlan(keys, today);
  const write = plan.write ?? (o.force && keys.includes(autoKey(today)) ? autoKey(today) : null);
  if (!write) return null;
  if (!(await vaultPut(write, snapshotNow(storage)))) return null;
  await Promise.all(plan.remove.map((k) => vaultDel(k)));
  bump();
  return write;
}

let lastAutoDay: string | null = null;
let autoBusy = false;
/**
 * Al abrir, al volver a la app o cada tanto: si cambió el día desde la última copia, copia del día nuevo.
 * Sin misión o con una carrera en curso no cuenta como intento: se reintenta en la próxima.
 */
export async function autoSnapshotIfNewDay(today: string = dayKey()): Promise<void> {
  if (lastAutoDay === today || autoBusy) return;
  if (profileStore.get() === null || !updateAllowed(runStore.get().status)) return;
  autoBusy = true;
  try {
    await autoSnapshot(today);
    lastAutoDay = today;
  } finally {
    autoBusy = false;
  }
}

const EMERGENCY_DELAY_MS = 1500;
/** Identifica esta sesión de la app (de carga a cierre): una copia de emergencia por sesión. */
const SESSION = new Date().toISOString();
let emergencyTimer: ReturnType<typeof setTimeout> | null = null;
let emergencySaved = 0;

/**
 * Una escritura falló por cuota: lo que hay en memoria se copia a la bóveda (IndexedDB, cuota aparte y mucho mayor).
 * Si la app se cierra antes de liberar lugar, se recupera desde Ajustes → Respaldo. Agrupa ráfagas de errores;
 * `onSaved` recibe si es la primera de la sesión (para avisar una sola vez).
 */
export function scheduleEmergencyCopy(onSaved: (first: boolean) => void): void {
  if (emergencyTimer !== null) return;
  emergencyTimer = setTimeout(() => {
    emergencyTimer = null;
    void emergencyCopy().then((ok) => ok && onSaved(emergencySaved++ === 0));
  }, EMERGENCY_DELAY_MS);
}

async function emergencyCopy(session = SESSION): Promise<boolean> {
  const storage = getLocalStorage();
  if (!storage || profileStore.get() === null || simActive()) return false;
  if (!(await vaultPut(sosKey(session), snapshotNow(storage)))) return false;
  await Promise.all(sosRemove(await vaultKeys()).map((k) => vaultDel(k)));
  bump();
  return true;
}

export interface AutoCopy {
  key: string;
  /** auto = la diaria; sos = de emergencia (almacenamiento lleno) */
  kind: 'auto' | 'sos';
  /** se conserva por ser la última de su semana (ya no es de los últimos días) */
  weekly: boolean;
  /** la huella no cierra: la copia se dañó en la bóveda */
  damaged: boolean;
  day: string;
  at: string;
  counts: ImportCounts;
  inspection: Inspection;
}

const hhmm = (iso: string) => {
  const d = new Date(iso);
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
};

/** Copias guardadas en el teléfono (diarias y de emergencia), de la más nueva a la más vieja, listas para abrir en la hoja de importación. */
export async function autoCopies(): Promise<AutoCopy[]> {
  const keys = (await vaultKeys()).filter((k) => isAutoKey(k) || isSosKey(k));
  const autoDays = keys.filter(isAutoKey).map(autoDay);
  const out: AutoCopy[] = [];
  for (const key of keys) {
    const s = await vaultGet<Snapshot>(key);
    if (!s?.backup || typeof s.at !== 'string') continue;
    const plan = planImport(s.backup, importTargets(), readerOpts());
    const kind = isSosKey(key) ? 'sos' : 'auto';
    const day = kind === 'sos' ? dayKey(new Date(key.slice(SOS_PREFIX.length))) : autoDay(key);
    const fileName = kind === 'sos' ? `Copia de emergencia ${fmtDay(day)} ${hhmm(s.at)}` : `Copia automática ${fmtDay(day)}`;
    const damaged = plan.integrity.sum === 'mismatch' || plan.integrity.short.length > 0;
    const weekly = kind === 'auto' && isWeekly(day, autoDays);
    out.push({ key, kind, weekly, damaged, day, at: s.at, counts: plan.counts, inspection: { ok: true, backup: s.backup, plan, fileName } });
  }
  out.sort((a, b) => (a.at < b.at ? 1 : a.at > b.at ? -1 : 0));
  return out;
}

export { vaultAvailable };

/**
 * «Borrar todos los datos»: los almacenes, lo que vive fuera de ellos (carrera en curso, marca de simulación) y las
 * copias de la bóveda, que guardan el historial entero. Antes quedaban las copias: «se borra TODO» no era cierto y
 * cualquiera con el teléfono podía restaurarlo desde Ajustes → Respaldo. Nunca durante una carrera.
 */
export async function wipeAll(o: { reload?: () => void } = {}): Promise<boolean> {
  if (!updateAllowed(runStore.get().status)) return false;
  resetAllStores();
  try {
    const keys = Object.keys(localStorage).filter((k) => k.startsWith(STORAGE_PREFIX) && k !== STORAGE_KEYS.boot);
    keys.forEach((k) => localStorage.removeItem(k));
  } catch {
    /* sin almacenamiento: no hay nada que borrar */
  }
  await Promise.all((await vaultKeys()).map((k) => vaultDel(k)));
  bump();
  (o.reload ?? reloadPage)();
  return true;
}
