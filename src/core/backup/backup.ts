import type { StorageLike } from '@/core/storage/localStore';
import { daysBetween, type DayKey } from '@/core/time/dates';

export const BACKUP_FORMAT = 'deficit-os-backup';
export const BACKUP_SCHEMA = 1;

/** Claves que no se respaldan: estado efímero del dispositivo. */
export const BACKUP_EXCLUDE = ['boot', 'activeRun', 'activeRoutine', 'sim'] as const;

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
  /** elementos de cada sección al exportar (desde v0.0.81: sirve para ver si llegó entero) */
  items?: Record<string, number>;
  /** huella de `keys` (desde v0.0.81): si no coincide, el archivo se tocó o llegó cortado */
  sum?: string;
  /** exportado en modo simulación: datos de prueba (desde v0.0.85) */
  sim?: true;
}

/**
 * JSON con las claves de cada objeto ordenadas: el mismo contenido da siempre el mismo texto,
 * aunque otra herramienta reordene o reformatee el archivo.
 */
export function canonical(v: unknown): string {
  if (Array.isArray(v)) return `[${v.map((x) => (x === undefined || typeof x === 'function' ? 'null' : canonical(x))).join(',')}]`;
  if (v !== null && typeof v === 'object') {
    const o = v as Record<string, unknown>;
    const ks = Object.keys(o)
      .filter((k) => o[k] !== undefined && typeof o[k] !== 'function')
      .sort();
    return `{${ks.map((k) => `${JSON.stringify(k)}:${canonical(o[k])}`).join(',')}}`;
  }
  return JSON.stringify(v) ?? 'null';
}

/** Hash de 64 bits (dos carriles de 32, mezcla tipo cyrb53). Detecta cambios y cortes, no es criptográfico. */
export function hash64(s: string): string {
  let h1 = 0xdeadbeef ^ s.length;
  let h2 = 0x41c6ce57 ^ s.length;
  for (let i = 0; i < s.length; i++) {
    const c = s.charCodeAt(i);
    h1 = Math.imul(h1 ^ c, 2654435761);
    h2 = Math.imul(h2 ^ c, 1597334677);
  }
  h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507);
  h1 ^= Math.imul(h2 ^ (h2 >>> 13), 3266489909);
  h2 = Math.imul(h2 ^ (h2 >>> 16), 2246822507);
  h2 ^= Math.imul(h1 ^ (h1 >>> 13), 3266489909);
  const hex = (n: number) => (n >>> 0).toString(16).padStart(8, '0');
  return hex(h2) + hex(h1);
}

const SUM_PREFIX = 'c64:';
/** Huella del contenido de un respaldo. */
export const backupSum = (keys: Record<string, unknown>) => SUM_PREFIX + hash64(canonical(keys));

/** La huella corta que ve el usuario (al exportar y al importar): «A1B2-C3D4». */
export function fingerprint(sum: string | undefined): string | null {
  if (!sum?.startsWith(SUM_PREFIX)) return null;
  const h = sum.slice(SUM_PREFIX.length).toUpperCase();
  return h.length >= 8 ? `${h.slice(0, 4)}-${h.slice(4, 8)}` : null;
}

/** ok = coincide; absent = respaldo anterior a la huella (o sin ella); mismatch = el contenido cambió. */
export type SumCheck = 'ok' | 'absent' | 'mismatch';
export function checkSum(b: Pick<Backup, 'keys' | 'sum'>): SumCheck {
  if (typeof b.sum !== 'string' || !b.sum.startsWith(SUM_PREFIX)) return 'absent';
  return backupSum(b.keys) === b.sum ? 'ok' : 'mismatch';
}

const isRec = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v);
const size = (v: unknown) => (Array.isArray(v) ? v.length : isRec(v) ? Object.keys(v).length : 0);

/** Cómo se cuentan los elementos de las secciones que no son una lista. null = configuración (no se cuenta). */
const COUNTERS: Readonly<Record<string, ((d: unknown) => number) | null>> = {
  profile: null,
  settings: null,
  ui: null,
  plan: null,
  events: (d) => (isRec(d) ? size(d.inbox) : 0),
  photos: (d) => (isRec(d) ? Object.values(d).filter((p) => p !== null && p !== undefined).length : 0),
  cravings: (d) => (isRec(d) ? size(d.log) : 0),
  phrases: (d) => (isRec(d) && isRec(d.mine) ? Object.values(d.mine).reduce<number>((n, l) => n + size(l), 0) : 0),
};

/** Elementos de una sección (pesajes, carreras, días…), o null si es configuración. */
export function sectionCount(name: string, env: unknown): number | null {
  const data = isRec(env) ? env.data : undefined;
  const f = COUNTERS[name];
  if (f === null) return null;
  return f ? f(data) : size(data);
}

export interface BuildMeta {
  app: string;
  version: string;
  campaign?: number;
  now: Date;
  /** Texto de reemplazo para una clave ilegible en disco (lo que el store tiene en memoria). */
  fallback?: (name: string) => string | null;
  /** la app está en modo simulación */
  sim?: boolean;
}

/** Arma el respaldo leyendo las claves conocidas del almacenamiento. */
export function buildBackup(storage: StorageLike, keys: Readonly<Record<string, string>>, meta: BuildMeta): Backup {
  const out: Record<string, unknown> = {};
  const read = (raw: string | null | undefined) => {
    if (raw === null || raw === undefined) return undefined;
    try {
      return JSON.parse(raw) as unknown;
    } catch {
      return undefined;
    }
  };
  for (const [name, key] of Object.entries(keys)) {
    if ((BACKUP_EXCLUDE as readonly string[]).includes(name)) continue;
    const raw = storage.getItem(key);
    if (raw === null) continue;
    // clave corrupta en disco: sale de memoria si se puede; si no, se omite (no rompe el respaldo entero)
    const v = read(raw) ?? read(meta.fallback?.(name));
    if (v !== undefined) out[name] = v;
  }
  const items: Record<string, number> = {};
  for (const [name, env] of Object.entries(out)) {
    const n = sectionCount(name, env);
    if (n !== null) items[name] = n;
  }
  return {
    format: BACKUP_FORMAT,
    schema: BACKUP_SCHEMA,
    app: meta.app,
    version: meta.version,
    ...(meta.campaign ? { campaign: meta.campaign } : {}),
    exportedAt: meta.now.toISOString(),
    keys: out,
    items,
    sum: backupSum(out),
    ...(meta.sim ? { sim: true as const } : {}),
  };
}

/** Nombre del archivo: día y, si se da, hora (dos exportaciones el mismo día no se pisan). */
export const backupFilename = (day: string, hhmm?: string, sim = false) =>
  `deficit-os-${sim ? 'simulacion' : 'respaldo'}-${day}${hhmm ? `-${hhmm.replace(':', '')}` : ''}.json`;

/** Días sin exportar a partir de los cuales el respaldo está vencido. */
export const BACKUP_STALE_DAYS = 7;

/**
 * Semanas vencidas sin respaldo: 0 al día, 1 con 7+ días, 2 con 14+…
 * Si nunca se exportó, cuenta desde el inicio de la misión (el día 1 no se reta a nadie).
 */
export function backupDebtWeeks(lastDay: DayKey | null, since: DayKey, today: DayKey): number {
  return Math.max(0, Math.floor(daysBetween(lastDay ?? since, today) / BACKUP_STALE_DAYS));
}
