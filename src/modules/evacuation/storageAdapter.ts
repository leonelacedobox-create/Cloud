import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { DEFAULT_EVAC, normalizeEvac, parseEvac, type EvacConfig, type EvacState } from './config';

/**
 * Almacén propio del add-on (`dos:evac`, sobre `{v, data}` como todos): no toca carreras, pesajes, días ni ajustes.
 * Entra en respaldos, simulación y «borrar todo». Un respaldo viejo sin esta clave deja los valores por defecto.
 * `version` es el schemaVersion del formato (el `v` del sobre): subirlo obliga a escribir la migración en parseEvac.
 */
export const evacStore = createPersistedStore<EvacState>({
  key: STORAGE_KEYS.evac,
  version: 1,
  initial: { config: DEFAULT_EVAC },
  parse: parseEvac,
});

export const useEvacConfig = (): EvacConfig => useStore(evacStore).config;

/** Cambia uno o más campos; el resultado pasa por los mismos topes que la lectura del disco. */
export function setEvacConfig(patch: Partial<EvacConfig>): void {
  const cur = evacStore.get();
  evacStore.set({ ...cur, config: normalizeEvac({ ...cur.config, ...patch }) });
}

export const resetEvacConfig = (): void => setEvacConfig(DEFAULT_EVAC);
