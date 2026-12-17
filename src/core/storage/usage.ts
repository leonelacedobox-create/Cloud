import { STORAGE_PREFIX } from '@/config/app';
import type { StorageLike } from './localStore';
import { dec } from '@/core/format/number';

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
  if (n < 1024 * 1024) return `${dec(n / 1024)} KB`;
  if (n < 1024 ** 3) return `${dec(n / 1024 / 1024, 2)} MB`;
  return `${dec(n / 1024 ** 3)} GB`;
}
