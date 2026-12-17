/**
 * Presupuesto de localStorage. Chrome acepta ~5,2 millones de caracteres; Safari cuenta 2 bytes por carácter
 * sobre 5 MB (~2,6 millones). Se mide como `storageBytes` (caracteres × 2) contra 5 MiB: el límite más estricto.
 */
export const LOCAL_BUDGET_BYTES = 5 * 1024 * 1024;
export const STORAGE_WARN = 0.6;
export const STORAGE_FULL = 0.85;

export type StorageLevel = 'ok' | 'warn' | 'full';
export const STORAGE_LEVELS: readonly StorageLevel[] = ['ok', 'warn', 'full'];

export const storageFraction = (bytes: number) => bytes / LOCAL_BUDGET_BYTES;
export function storageLevel(bytes: number): StorageLevel {
  const f = storageFraction(bytes);
  return f >= STORAGE_FULL ? 'full' : f >= STORAGE_WARN ? 'warn' : 'ok';
}
export const levelRank = (l: StorageLevel | undefined) => (l ? STORAGE_LEVELS.indexOf(l) : 0);
