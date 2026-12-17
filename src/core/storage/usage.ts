import { STORAGE_PREFIX } from '@/config/app';
import type { StorageLike } from './localStore';

/** Bytes aproximados (UTF-16) que ocupa la app en localStorage. */
export function storageBytes(storage: (StorageLike & { length: number; key(i: number): string | null }) | null): number {
  if (!storage) return 0;
  let total = 0;
  for (let i = 0; i < storage.length; i++) {
    const k = storage.key(i);
    if (!k || !k.startsWith(STORAGE_PREFIX)) continue;
    total += (k.length + (storage.getItem(k)?.length ?? 0)) * 2;
  }
  return total;
}

export function fmtBytes(n: number): string {
  if (n < 1024) return `${n} B`;
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`;
  if (n < 1024 ** 3) return `${(n / 1024 / 1024).toFixed(2)} MB`;
  return `${(n / 1024 ** 3).toFixed(1)} GB`;
}
