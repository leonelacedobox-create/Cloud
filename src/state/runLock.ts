import { createStore } from '@/core/store/store';
import { runStore } from './run';
import { settingsStore } from './settings';

/**
 * Bloqueo anti-toques: en el bolsillo o con la mano sudada se pausaba o se apagaba el mapa sin querer. Bloqueado,
 * una capa tapa toda la pantalla (números a la vista) y sólo se libera manteniendo apretado.
 */
export const UNLOCK_HOLD_MS = 1500;

export const runLockStore = createStore(false);

export const lockRun = () => runLockStore.set(true);
export const unlockRun = () => runLockStore.set(false);

const active = () => {
  const st = runStore.get().status;
  return st === 'running' || st === 'paused';
};

/** Fuera de carrera nunca queda bloqueado; al largar se bloquea solo si está activado el automático. */
let prev = runStore.get().status;
runStore.subscribe(() => {
  const st = runStore.get().status;
  if (!active()) runLockStore.set(false);
  else if (prev !== 'running' && prev !== 'paused' && st === 'running' && settingsStore.get().autoLock) runLockStore.set(true);
  prev = st;
});
