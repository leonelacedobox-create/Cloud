import { useSyncExternalStore } from 'react';
import { getLocalStorage, type StorageLike } from './localStore';

/**
 * Store persistente genérico sobre localStorage.
 * - Formato en disco: { v: <versión de esquema>, data: <T> }
 * - `parse` valida y migra lo leído; si devuelve null se usa `initial`.
 * - Escritura síncrona en cada `set` (datos chicos). Los datos pesados
 *   (rutas GPS, fotos) van en claves propias para no reserializar todo.
 */
export interface PersistedStoreOptions<T> {
  key: string;
  version: number;
  initial: T;
  parse: (data: unknown, fromVersion: number) => T | null;
  storage?: StorageLike | null;
}

export interface PersistedStore<T> {
  readonly key: string;
  get(): T;
  set(next: T | ((prev: T) => T)): void;
  reset(): void;
  /** Relee desde disco (import de backup / otra pestaña). */
  reload(): void;
  subscribe(fn: () => void): () => void;
  /** Error del último guardado (cuota llena, modo privado). */
  lastError(): Error | null;
}

const registry: PersistedStore<unknown>[] = [];

export function createPersistedStore<T>(opts: PersistedStoreOptions<T>): PersistedStore<T> {
  const { key, version, initial, parse } = opts;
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

  const write = () => {
    const s = getStorage();
    if (!s) {
      error = new Error('Almacenamiento no disponible');
      return;
    }
    try {
      s.setItem(key, JSON.stringify({ v: version, data: state }));
      error = null;
    } catch (e) {
      error = e instanceof Error ? e : new Error(String(e));
    }
  };

  const emit = () => listeners.forEach((l) => l());

  const store: PersistedStore<T> = {
    key,
    get: () => state,
    set(next) {
      const value = typeof next === 'function' ? (next as (p: T) => T)(state) : next;
      if (Object.is(value, state)) return;
      state = value;
      write();
      emit();
    },
    reset() {
      state = initial;
      try {
        getStorage()?.removeItem(key);
      } catch {
        /* ignorar */
      }
      emit();
    },
    reload() {
      state = read();
      emit();
    },
    subscribe(fn) {
      listeners.add(fn);
      return () => listeners.delete(fn);
    },
    lastError: () => error,
  };

  registry.push(store as PersistedStore<unknown>);
  return store;
}

/** Suscripción React al store completo. */
export function useStore<T>(store: PersistedStore<T>): T {
  return useSyncExternalStore(store.subscribe, store.get, store.get);
}

/** Borra todos los stores registrados (reset total del dispositivo). */
export function resetAllStores(): void {
  registry.forEach((s) => s.reset());
}

export function allStores(): readonly PersistedStore<unknown>[] {
  return registry;
}

// Sincronización entre pestañas abiertas del mismo origen.
if (typeof window !== 'undefined') {
  window.addEventListener('storage', (e) => {
    const s = registry.find((r) => r.key === e.key);
    s?.reload();
  });
}
