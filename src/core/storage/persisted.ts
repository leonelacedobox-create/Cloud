import { useReadable } from '@/core/store/store';
import { getLocalStorage, type StorageLike } from './localStore';

/**
 * Store persistente genérico sobre localStorage.
 * - Formato en disco: { v: <versión de esquema>, data: <T> }
 * - `parse` valida y migra lo leído; si devuelve null se usa `initial`.
 * - El estado en memoria cambia al instante; la escritura a disco se agrupa
 *   (WRITE_DELAY_MS) para no serializar todo el store dentro del toque del
 *   usuario. Se fuerza al ocultar/cerrar la app (flushAllStores).
 * - Los datos pesados (rutas GPS, fotos) van en claves propias.
 */
const WRITE_DELAY_MS = 60;

interface PersistedStoreOptions<T> {
  key: string;
  version: number;
  initial: T;
  parse: (data: unknown, fromVersion: number) => T | null;
  storage?: StorageLike | null;
  /** Escritura diferida. Por defecto: sí con localStorage real, no con un storage inyectado (tests). */
  defer?: boolean;
}

export interface PersistedStore<T> {
  readonly key: string;
  /** Versión de esquema con la que escribe. */
  readonly version: number;
  get(): T;
  set(next: T | ((prev: T) => T)): void;
  reset(): void;
  /** Relee desde disco (import de backup / otra pestaña). */
  reload(): void;
  subscribe(fn: () => void): () => void;
  /** Error del último guardado (cuota llena, modo privado). */
  lastError(): Error | null;
  /** Escribe ya si hay cambios pendientes. */
  flush(): void;
  /** Valida un sobre { v, data } ajeno (respaldo) con el mismo parse/migración, sin escribir nada. */
  validate(env: unknown): EnvelopeCheck<T>;
  /** El sobre { v, data } del estado en memoria, tal como se escribiría. */
  serialize(): string;
}

/** ok = se puede cargar (value ya migrado); future = esquema más nuevo que esta app; invalid = no parsea. */
export type EnvelopeCheck<T = unknown> = { status: 'ok'; value: T } | { status: 'future' } | { status: 'invalid' };

const registry: PersistedStore<unknown>[] = [];

/**
 * Aviso global cuando una escritura falla (cuota llena, modo privado). `fresh`: ese store venía guardando bien (para
 * avisar una sola vez: si no, un aviso que se anota en un store sin lugar vuelve a fallar y a avisar en bucle).
 */
let onWriteError: ((key: string, e: Error, fresh: boolean) => void) | null = null;
export const setWriteErrorHandler = (fn: ((key: string, e: Error, fresh: boolean) => void) | null) => {
  onWriteError = fn;
};
/** Aviso cuando todo lo que no había entrado quedó escrito (se liberó lugar). */
let onWriteRecovered: (() => void) | null = null;
export const setWriteRecoveredHandler = (fn: (() => void) | null) => {
  onWriteRecovered = fn;
};

/**
 * Stores cuya última escritura falló. No esperan a su próximo cambio: se reintentan cuando otro store achica lo que
 * ocupa en disco (compactar, recomprimir o borrar fotos) y al ocultar o cerrar la app. Si no, «liberá lugar» no
 * alcanzaba: lo que había fallado seguía sólo en memoria y se perdía al cerrar.
 */
const failing = new Set<{ flush(): void }>();
let retryQueued = false;
function retryFailing() {
  if (retryQueued || failing.size === 0) return;
  retryQueued = true;
  queueMicrotask(() => {
    retryQueued = false;
    [...failing].forEach((s) => s.flush());
  });
}

export function createPersistedStore<T>(opts: PersistedStoreOptions<T>): PersistedStore<T> {
  const { key, version, initial, parse } = opts;
  const defer = opts.defer ?? opts.storage === undefined;
  let timer: ReturnType<typeof setTimeout> | null = null;
  let storage: StorageLike | null | undefined = opts.storage;
  const getStorage = () => (storage === undefined ? (storage = getLocalStorage()) : storage);

  const listeners = new Set<() => void>();
  let error: Error | null = null;

  const read = (): T => {
    const s = getStorage();
    if (!s) return initial;
    try {
      const raw = s.getItem(key);
      if (!raw) return initial;
      const env = JSON.parse(raw) as { v?: unknown; data?: unknown };
      const from = typeof env?.v === 'number' ? env.v : 0;
      if (from > version) return initial; // datos de una versión futura: no tocar
      return parse(env.data, from) ?? initial;
    } catch {
      return initial;
    }
  };

  let state: T = read();
  /** caracteres que ocupa en disco (para saber cuándo una escritura libera lugar) */
  let onDisk = (() => {
    try {
      return getStorage()?.getItem(key)?.length ?? 0;
    } catch {
      return 0;
    }
  })();

  const emit = () => listeners.forEach((l) => l());

  /** `retry`: reintento sin cambios nuevos; si vuelve a fallar no se avisa (ya se avisó y no se perdió nada nuevo). */
  const write = (retry = false) => {
    timer = null;
    const before = error;
    const s = getStorage();
    if (!s) {
      error = new Error('Almacenamiento no disponible');
    } else {
      try {
        const raw = store.serialize();
        s.setItem(key, raw);
        error = null;
        const freed = raw.length < onDisk;
        onDisk = raw.length;
        settle(freed);
      } catch (e) {
        error = e instanceof Error ? e : new Error(String(e));
        failing.add(store);
        if (!retry) onWriteError?.(key, error, before === null);
      }
    }
    // Si cambió el estado de error después de notificar, avisar de nuevo.
    if (defer && (before === null) !== (error === null)) emit();
  };

  const cancel = () => {
    if (timer !== null) clearTimeout(timer);
    timer = null;
  };

  /** Este store quedó al día con el disco: sale de los pendientes; si liberó lugar, reintenta los demás. */
  const settle = (freed: boolean) => {
    const was = failing.size;
    failing.delete(store);
    if (was > 0 && failing.size === 0) onWriteRecovered?.();
    else if (freed) retryFailing();
  };

  const store: PersistedStore<T> = {
    key,
    version,
    get: () => state,
    set(next) {
      const value = typeof next === 'function' ? (next as (p: T) => T)(state) : next;
      if (Object.is(value, state)) return;
      state = value;
      if (!defer) write();
      else if (timer === null) timer = setTimeout(write, WRITE_DELAY_MS);
      emit();
    },
    flush() {
      if (timer !== null) {
        cancel();
        write();
      } else if (error !== null) write(true); // la última falló: se reintenta aunque no haya cambios nuevos
    },
    reset() {
      cancel();
      state = initial;
      error = null;
      try {
        getStorage()?.removeItem(key);
      } catch {
        /* ignorar */
      }
      const freed = onDisk > 0;
      onDisk = 0;
      settle(freed);
      emit();
    },
    reload() {
      cancel();
      state = read();
      // lo de memoria es lo del disco: no queda nada pendiente
      error = null;
      try {
        onDisk = getStorage()?.getItem(key)?.length ?? 0;
      } catch {
        onDisk = 0;
      }
      failing.delete(store); // descartado a propósito (importación, otra pestaña): no se anuncia como guardado
      emit();
    },
    subscribe(fn) {
      listeners.add(fn);
      return () => listeners.delete(fn);
    },
    lastError: () => error,
    serialize: () => JSON.stringify({ v: version, data: state }),
    validate(env) {
      const invalid = { status: 'invalid' } as const;
      if (!env || typeof env !== 'object' || Array.isArray(env)) return invalid;
      const { v, data } = env as { v?: unknown; data?: unknown };
      if (typeof v !== 'number' || !Number.isInteger(v) || v < 0) return invalid;
      if (v > version) return { status: 'future' };
      try {
        const value = parse(data, v);
        return value === null ? invalid : { status: 'ok', value };
      } catch {
        return invalid;
      }
    },
  };

  registry.push(store as PersistedStore<unknown>);
  return store;
}

/** Suscripción React al store completo. */
export function useStore<T>(store: PersistedStore<T>): T {
  return useReadable(store);
}

/** Borra todos los stores registrados (reset total del dispositivo). */
export function resetAllStores(): void {
  registry.forEach((s) => s.reset());
}


/** Fuerza la escritura de todo lo pendiente (antes de exportar, al ocultar o cerrar). */
export function flushAllStores(): void {
  registry.forEach((s) => s.flush());
}

if (typeof window !== 'undefined') {
  window.addEventListener('pagehide', flushAllStores);
  document.addEventListener('visibilitychange', () => document.visibilityState === 'hidden' && flushAllStores());
}

// Sincronización entre pestañas abiertas del mismo origen.
if (typeof window !== 'undefined') {
  window.addEventListener('storage', (e) => {
    const s = registry.find((r) => r.key === e.key);
    s?.reload();
  });
}
