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
export const WRITE_DELAY_MS = 60;

export interface PersistedStoreOptions<T> {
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

/** Aviso global cuando una escritura falla (cuota llena, modo privado). */
let onWriteError: ((key: string, e: Error) => void) | null = null;
export const setWriteErrorHandler = (fn: ((key: string, e: Error) => void) | null) => {
  onWriteError = fn;
};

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

  const emit = () => listeners.forEach((l) => l());

  const write = () => {
    timer = null;
    const before = error;
    const s = getStorage();
    if (!s) {
      error = new Error('Almacenamiento no disponible');
    } else {
      try {
        s.setItem(key, store.serialize());
        error = null;
      } catch (e) {
        error = e instanceof Error ? e : new Error(String(e));
        onWriteError?.(key, error);
      }
    }
    // Si cambió el estado de error después de notificar, avisar de nuevo.
    if (defer && (before === null) !== (error === null)) emit();
  };

  const cancel = () => {
    if (timer !== null) clearTimeout(timer);
    timer = null;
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
      }
    },
    reset() {
      cancel();
      state = initial;
      try {
        getStorage()?.removeItem(key);
      } catch {
        /* ignorar */
      }
      emit();
    },
    reload() {
      cancel();
      state = read();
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

export function allStores(): readonly PersistedStore<unknown>[] {
  return registry;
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
