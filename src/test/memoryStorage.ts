import type { StorageLike } from '@/core/storage/localStore';

/** localStorage en memoria para tests. */
export function memoryStorage(seed: Record<string, string> = {}) {
  const data: Record<string, string> = { ...seed };
  const s: StorageLike & { data: Record<string, string> } = {
    data,
    getItem: (k) => (k in data ? data[k]! : null),
    setItem: (k, v) => {
      data[k] = v;
    },
    removeItem: (k) => {
      delete data[k];
    },
  };
  return s;
}
