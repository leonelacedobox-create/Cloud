import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { DEFAULT_EVAC, isObj, normalizeEvac, type EvacConfig } from './config';
import { parseLive, type EvacLive } from './engine';

export interface EvacState {
  config: EvacConfig;
  /** evacuación en curso o recién resuelta (null: ninguna). Campo nuevo de C2 0.0.101: sin él, null. */
  live: EvacLive | null;
}

/** Lectura del almacén: un objeto (aunque venga incompleto o sin `live`) se repara; otra cosa es dato dañado. */
export function parseEvac(d: unknown): EvacState | null {
  if (!isObj(d)) return null;
  return { config: normalizeEvac(d.config), live: parseLive(d.live) };
}

/**
 * Almacén propio del add-on (`dos:evac`, sobre `{v, data}` como todos): no toca carreras, pesajes, días ni ajustes.
 * Entra en respaldos, simulación y «borrar todo». Un respaldo viejo sin esta clave deja los valores por defecto.
 * `version` es el schemaVersion del formato (el `v` del sobre): subirlo obliga a escribir la migración en parseEvac.
 */
export const evacStore = createPersistedStore<EvacState>({
  key: STORAGE_KEYS.evac,
  version: 1,
  initial: { config: DEFAULT_EVAC, live: null },
  parse: parseEvac,
});

export const useEvacConfig = (): EvacConfig => useStore(evacStore).config;

/** Cambia uno o más campos; el resultado pasa por los mismos topes que la lectura del disco. */
export function setEvacConfig(patch: Partial<EvacConfig>): void {
  const cur = evacStore.get();
  evacStore.set({ ...cur, config: normalizeEvac({ ...cur.config, ...patch }) });
}

export const resetEvacConfig = (): void => setEvacConfig(DEFAULT_EVAC);

/** Copia en disco de la evacuación en curso (la escribe la sesión cada pocos segundos y en cada cambio de estado). */
export const saveEvacLive = (live: EvacLive | null): void => evacStore.set({ ...evacStore.get(), live });
