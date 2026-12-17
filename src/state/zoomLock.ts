import { lockViewport } from '@/core/device/lockViewport';
import { updateAllowed } from '@/core/pwa/update';
import { runStore } from './run';

/** Zoom con pellizco permitido (accesibilidad), salvo en plena carrera: ahí un gesto accidental no puede mover el HUD. */
export const VIEWPORT_FREE = 'width=device-width, initial-scale=1, viewport-fit=cover';
export const VIEWPORT_LOCKED = `${VIEWPORT_FREE}, maximum-scale=1, user-scalable=no`;

export function startZoomLock(doc: Document = document) {
  let release: (() => void) | null = null;
  const meta = doc.querySelector('meta[name="viewport"]');
  const sync = () => {
    const lock = !updateAllowed(runStore.get().status);
    if (lock && !release) {
      release = lockViewport(doc);
      meta?.setAttribute('content', VIEWPORT_LOCKED);
    } else if (!lock && release) {
      release();
      release = null;
      meta?.setAttribute('content', VIEWPORT_FREE);
    }
  };
  sync();
  return runStore.subscribe(sync);
}
