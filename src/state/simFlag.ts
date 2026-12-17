import { STORAGE_KEYS } from '@/config/app';
import { getLocalStorage } from '@/core/storage/localStore';

/** Marca del modo simulación: desde cuándo y con qué semilla. Vive fuera de los stores (no entra en respaldos). */
export interface SimFlag {
  since: string;
  seed: number;
}

export function readSimFlag(): SimFlag | null {
  try {
    const raw = getLocalStorage()?.getItem(STORAGE_KEYS.sim);
    if (!raw) return null;
    const f = JSON.parse(raw) as Partial<SimFlag>;
    return typeof f.since === 'string' && typeof f.seed === 'number' ? { since: f.since, seed: f.seed } : null;
  } catch {
    return null;
  }
}

/** ¿Los datos en pantalla son de prueba? */
export const simActive = () => readSimFlag() !== null;
