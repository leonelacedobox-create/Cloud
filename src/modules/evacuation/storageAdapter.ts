import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { DEFAULT_EVAC, isObj, normalizeEvac, type EvacConfig } from './config';
import { parseLive, type EvacLive } from './engine';
import { keepTraces, MAX_LOG, parseLog, type EvacResult } from './results';

export interface EvacState {
  config: EvacConfig;
  /** evacuación en curso o recién resuelta (null: ninguna). Campo nuevo de C2 0.0.101: sin él, null. */
  live: EvacLive | null;
  /** cómo terminó cada evacuación con GPS, del más viejo al más nuevo. Campo nuevo de C2 0.0.104: sin él, vacío. */
  log: EvacResult[];
}

/** Lectura del almacén: un objeto (aunque venga incompleto, sin `live` o sin `log`) se repara; otra cosa es dato dañado. */
export function parseEvac(d: unknown): EvacState | null {
  if (!isObj(d)) return null;
  return { config: normalizeEvac(d.config), live: parseLive(d.live), log: parseLog(d.log) };
}

/**
 * Almacén propio del add-on (`dos:evac`, sobre `{v, data}` como todos): no toca carreras, pesajes, días ni ajustes.
 * Entra en respaldos, simulación y «borrar todo». Un respaldo viejo sin esta clave deja los valores por defecto.
 * `version` es el schemaVersion del formato (el `v` del sobre): subirlo obliga a escribir la migración en parseEvac.
 */
export const evacStore = createPersistedStore<EvacState>({
  key: STORAGE_KEYS.evac,
  version: 1,
  initial: { config: DEFAULT_EVAC, live: null, log: [] },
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

/** Combinar un respaldo: configuración y evacuación en curso, las del teléfono; resultados, los de los dos (sin repetir). */
export const mergeEvac = (cur: EvacState, inc: EvacState): EvacState => ({ ...cur, log: parseLog([...cur.log, ...inc.log]) });

/** Anota un resultado (o lo reemplaza, si ya estaba el de ese mismo final). */
export function putEvacResult(r: EvacResult): void {
  const cur = evacStore.get();
  const log = keepTraces([...cur.log.filter((x) => x.at !== r.at), r].sort((a, b) => a.at - b.at).slice(-MAX_LOG));
  evacStore.set({ ...cur, log });
}

/** Cambia un resultado ya anotado (la carrera recién guardada le pone su id). */
export function patchEvacResult(at: number, patch: Partial<EvacResult>): void {
  const cur = evacStore.get();
  if (!cur.log.some((x) => x.at === at)) return;
  evacStore.set({ ...cur, log: cur.log.map((x) => (x.at === at ? { ...x, ...patch } : x)) });
}

export function dropEvacResult(at: number): void {
  const cur = evacStore.get();
  if (cur.log.some((x) => x.at === at)) evacStore.set({ ...cur, log: cur.log.filter((x) => x.at !== at) });
}
