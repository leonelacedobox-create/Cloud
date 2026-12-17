import type { StorageLike } from '@/core/storage/localStore';
import type { EnvelopeCheck } from '@/core/storage/persisted';
import { BACKUP_EXCLUDE, BACKUP_FORMAT, BACKUP_SCHEMA, type Backup } from './backup';
import { integrityOf, type Integrity } from './contents';
import { KEY_LABEL } from './labels';

/** Tope del archivo a importar (localStorage no llega ni a la mitad). */
export const MAX_BACKUP_BYTES = 25 * 1024 * 1024;

export { KEY_LABEL };
const label = (name: string) => KEY_LABEL[name] ?? name;

export type ParsedBackup = { ok: true; backup: Backup } | { ok: false; error: string };

const isObj = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v);

/**
 * Lee y valida la estructura del archivo (no los datos de cada clave: eso es planImport).
 * Migra el formato del respaldo si viene de un esquema anterior.
 */
export function parseBackup(text: string): ParsedBackup {
  if (text.length > MAX_BACKUP_BYTES) return { ok: false, error: 'Archivo demasiado grande para ser un respaldo.' };
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch {
    return { ok: false, error: 'El archivo no es un JSON válido.' };
  }
  if (!isObj(raw) || raw.format !== BACKUP_FORMAT) return { ok: false, error: 'No es un respaldo de DEFICIT//OS.' };
  const schema = raw.schema;
  if (typeof schema !== 'number' || !Number.isInteger(schema) || schema < 1) return { ok: false, error: 'Respaldo dañado: esquema ilegible.' };
  if (schema > BACKUP_SCHEMA) return { ok: false, error: `Respaldo de una versión más nueva de la app (esquema ${schema}). Actualizá primero.` };
  if (!isObj(raw.keys)) return { ok: false, error: 'Respaldo dañado: no trae datos.' };
  return {
    ok: true,
    backup: migrateBackup({
      format: BACKUP_FORMAT,
      schema,
      app: typeof raw.app === 'string' ? raw.app : '',
      version: typeof raw.version === 'string' ? raw.version : '',
      ...(Number.isInteger(raw.campaign) && (raw.campaign as number) >= 1 ? { campaign: raw.campaign as number } : {}),
      exportedAt: typeof raw.exportedAt === 'string' ? raw.exportedAt : '',
      keys: raw.keys,
      ...(isObj(raw.items) ? { items: cleanItems(raw.items) } : {}),
      ...(typeof raw.sum === 'string' ? { sum: raw.sum } : {}),
      ...(raw.sim === true ? { sim: true as const } : {}),
    }),
  };
}

/** Conteos anotados al exportar: solo enteros ≥ 0 (lo demás se descarta). */
const cleanItems = (o: Record<string, unknown>) =>
  Object.fromEntries(Object.entries(o).filter((e): e is [string, number] => Number.isInteger(e[1]) && (e[1] as number) >= 0));

/**
 * Lleva un respaldo de cualquier esquema conocido al actual. Hoy existe solo el esquema 1;
 * cada cambio futuro agrega un paso acá (los datos de cada clave los migra su propio store).
 */
export function migrateBackup(b: Backup): Backup {
  return { ...b, schema: BACKUP_SCHEMA };
}

/** Un store destino: su nombre en el respaldo, su clave real y su validador. */
export interface StoreTarget {
  name: string;
  key: string;
  validate(env: unknown): EnvelopeCheck;
}

/** missing = el teléfono de origen nunca lo guardó (valor por defecto): queda vacío. */
export type KeyStatus = 'ok' | 'future' | 'invalid' | 'missing';

export interface PlanEntry {
  name: string;
  label: string;
  key: string;
  status: KeyStatus;
  /** Valor ya migrado (solo con status ok). */
  value?: unknown;
}

export interface ImportCounts {
  weights: number;
  runs: number;
  days: number;
  strength: number;
  /** sesiones (rutinas, HIIT, calentar…) */
  workouts: number;
  photos: number;
  /** C2: medidas, antojos registrados, dosis de cafeína y dolores */
  measures: number;
  cravings: number;
  caffeine: number;
  pains: number;
}

export interface ImportPlan {
  entries: PlanEntry[];
  /** Se puede importar: perfil válido y ninguna clave dañada o futura. */
  ok: boolean;
  blockers: string[];
  warnings: string[];
  counts: ImportCounts;
  /** huella y conteos anotados al exportar contra lo que trae el archivo */
  integrity: Integrity;
}

/** La app que lee el respaldo (para avisar si viene de una más nueva). */
export interface AppRef {
  version: string;
  campaign: number;
}

const parts = (v: string) => v.split(/[^0-9]+/).filter(Boolean).map(Number);
/** >0 si a es más nueva que b (campaña primero, después versión numérica). */
export function compareApp(a: AppRef, b: AppRef): number {
  if (a.campaign !== b.campaign) return a.campaign - b.campaign;
  const x = parts(a.version);
  const y = parts(b.version);
  for (let i = 0; i < Math.max(x.length, y.length); i++) {
    const d = (x[i] ?? 0) - (y[i] ?? 0);
    if (d) return d;
  }
  return 0;
}

/** Margen para relojes desfasados entre teléfonos. */
const CLOCK_SLACK_MS = 36 * 3600e3;

const len = (v: unknown) => (Array.isArray(v) ? v.length : isObj(v) ? Object.keys(v).length : 0);

/**
 * Revisa clave por clave con el parse/migración de cada store. No escribe nada.
 * `requireProfile: false` solo para deshacer: volver a un teléfono vacío es válido.
 */
export function planImport(b: Backup, targets: readonly StoreTarget[], o: { requireProfile?: boolean; app?: AppRef; now?: Date } = {}): ImportPlan {
  const known = new Set(targets.map((t) => t.name));
  const entries: PlanEntry[] = targets.map((t) => {
    const base = { name: t.name, label: label(t.name), key: t.key };
    if (!(t.name in b.keys)) return { ...base, status: 'missing' };
    const c = t.validate(b.keys[t.name]);
    return c.status === 'ok' ? { ...base, status: 'ok', value: c.value } : { ...base, status: c.status };
  });

  const blockers: string[] = [];
  const of = (s: KeyStatus) => entries.filter((e) => e.status === s).map((e) => e.label);
  const profile = entries.find((e) => e.name === 'profile');
  const profileOk = profile?.status === 'ok' || (o.requireProfile === false && profile?.status === 'missing');
  if (!profileOk) blockers.push('El respaldo no trae un perfil válido: no hay misión que restaurar.');
  const future = of('future');
  if (future.length) blockers.push(`Datos de una versión más nueva en: ${future.join(', ')}. Actualizá la app.`);
  const bad = of('invalid').filter((l) => l !== label('profile'));
  if (bad.length) blockers.push(`Datos dañados en: ${bad.join(', ')}.`);

  const warnings: string[] = [];
  const unknown = Object.keys(b.keys).filter((k) => !known.has(k) && !(BACKUP_EXCLUDE as readonly string[]).includes(k));
  if (unknown.length) warnings.push(`Se ignoran claves desconocidas: ${unknown.join(', ')}.`);
  if (b.sim) warnings.push('Es un respaldo del modo simulación: son datos de prueba, no tu campaña.');
  const from = { version: b.version, campaign: b.campaign ?? 1 };
  if (o.app && b.version && compareApp(from, o.app) > 0) {
    warnings.push(`Viene de una versión más nueva de la app (C${from.campaign} · v${from.version}): lo que esta no conoce se ignora.`);
  }
  const at = Date.parse(b.exportedAt);
  if (o.now && Number.isFinite(at) && at - o.now.getTime() > CLOCK_SLACK_MS) warnings.push('Fecha de exportación en el futuro: revisá el reloj de los dos teléfonos.');

  const val = (n: string) => entries.find((e) => e.name === n && e.status === 'ok')?.value;
  return { entries, ok: blockers.length === 0, blockers, warnings, counts: countsOf(val), integrity: integrityOf(b) };
}

/** Cuenta lo importante de un juego de valores (del respaldo o del teléfono), con la misma regla. */
export function countsOf(val: (name: string) => unknown): ImportCounts {
  const photos = val('photos');
  return {
    weights: len(val('weights')),
    runs: len(val('runs')),
    days: len(val('days')),
    strength: len(val('strength')),
    workouts: len(val('workouts')),
    photos: (isObj(photos) ? Object.values(photos).filter((p) => p !== null && p !== undefined).length : 0) + len(val('gallery')),
    measures: len(val('measures')),
    cravings: len((val('cravings') as { log?: unknown } | undefined)?.log),
    caffeine: len(val('caffeine')),
    pains: len(val('pains')),
  };
}

export type ApplyResult = { ok: true; written: number } | { ok: false; error: string };

/**
 * Reemplazo exacto: borra todas las claves destino y escribe las del respaldo tal cual
 * (cada store migra al leer). Si algo falla a mitad (cuota), vuelve todo a como estaba.
 */
export function applyReplace(storage: StorageLike, b: Backup, plan: ImportPlan): ApplyResult {
  if (!plan.ok) return { ok: false, error: plan.blockers[0] ?? 'Respaldo inválido.' };
  const keys = plan.entries.map((e) => e.key);
  const before = new Map(keys.map((k) => [k, storage.getItem(k)] as const));
  let written = 0;
  try {
    keys.forEach((k) => storage.removeItem(k));
    for (const e of plan.entries) {
      if (e.status !== 'ok') continue;
      storage.setItem(e.key, JSON.stringify(b.keys[e.name]));
      written++;
    }
    return { ok: true, written };
  } catch (err) {
    keys.forEach((k) => {
      try {
        storage.removeItem(k);
        const v = before.get(k);
        if (v !== null && v !== undefined) storage.setItem(k, v);
      } catch {
        /* lo que no se pueda volver queda como estaba al fallar */
      }
    });
    const quota = err instanceof DOMException && (err.name === 'QuotaExceededError' || err.code === 22);
    return { ok: false, error: quota ? 'Sin espacio en el teléfono para importar. No se cambió nada.' : 'No se pudo escribir el respaldo. No se cambió nada.' };
  }
}
