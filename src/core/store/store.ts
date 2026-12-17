import { useSyncExternalStore } from 'react';

/** Store en memoria (no persistente) para estado de alta frecuencia: GPS, carrera en vivo. */
export interface Store<T> {
  get(): T;
  set(next: T | ((prev: T) => T)): void;
  subscribe(fn: () => void): () => void;
}

export function createStore<T>(initial: T): Store<T> {
  let state = initial;
  const listeners = new Set<() => void>();
  return {
    get: () => state,
    set(next) {
      const v = typeof next === 'function' ? (next as (p: T) => T)(state) : next;
      if (Object.is(v, state)) return;
      state = v;
      listeners.forEach((l) => l());
    },
    subscribe(fn) {
      listeners.add(fn);
      return () => listeners.delete(fn);
    },
  };
}

export interface Readable<T> {
  get(): T;
  subscribe(fn: () => void): () => void;
}

export function useReadable<T>(s: Readable<T>): T {
  return useSyncExternalStore(s.subscribe, s.get, s.get);
}
