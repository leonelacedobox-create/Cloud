import type { BeforeInstallPromptEvent } from '@/core/pwa/install';
import { swLabel, UPDATE_CHECK_MS } from '@/core/pwa/update';
import { flushAllStores } from '@/core/storage/persisted';
import { createStore } from '@/core/store/store';

export interface PwaState {
  /** hay un SW controlando la página (modo offline activo) */
  offlineReady: boolean;
  /** versión del SW activo */
  version: string | null;
  /** versión nueva instalada esperando */
  waiting: ServiceWorker | null;
  waitingVersion: string | null;
  /** aviso nativo de instalación (Chromium) guardado para usarlo desde un botón */
  installEvent: BeforeInstallPromptEvent | null;
  /** se instaló en esta sesión */
  installed: boolean;
}

export const pwaStore = createStore<PwaState>({ offlineReady: false, version: null, waiting: null, waitingVersion: null, installEvent: null, installed: false });

/** Captura el aviso de instalación (llega una vez, temprano) y la confirmación de instalada. */
export function listenInstall(onInstalled?: () => void) {
  if (typeof window === 'undefined') return;
  window.addEventListener('beforeinstallprompt', (e) => {
    e.preventDefault();
    pwaStore.set((s) => ({ ...s, installEvent: e as BeforeInstallPromptEvent }));
  });
  window.addEventListener('appinstalled', () => {
    pwaStore.set((s) => ({ ...s, installEvent: null, installed: true }));
    onInstalled?.();
  });
}

/** Abre el diálogo nativo. Devuelve true si el usuario aceptó. */
export async function promptInstall(): Promise<boolean> {
  const e = pwaStore.get().installEvent;
  if (!e) return false;
  await e.prompt();
  const { outcome } = await e.userChoice;
  // el evento es de un solo uso
  pwaStore.set((s) => ({ ...s, installEvent: null, installed: s.installed || outcome === 'accepted' }));
  return outcome === 'accepted';
}

function askVersion(w: ServiceWorker | null | undefined): Promise<string | null> {
  if (!w) return Promise.resolve(null);
  return new Promise((res) => {
    const ch = new MessageChannel();
    const t = setTimeout(() => res(null), 1500);
    ch.port1.onmessage = (e) => {
      clearTimeout(t);
      res(swLabel((e.data as { version?: string }).version));
    };
    w.postMessage({ type: 'VERSION' }, [ch.port2]);
  });
}

async function setWaiting(w: ServiceWorker) {
  pwaStore.set((s) => ({ ...s, waiting: w, waitingVersion: null }));
  const v = await askVersion(w);
  pwaStore.set((s) => (s.waiting === w ? { ...s, waitingVersion: v } : s));
}

/** Engancha el ciclo de vida del SW: versión activa, actualización en espera y chequeos periódicos. */
export function trackServiceWorker(reg: ServiceWorkerRegistration) {
  const sw = navigator.serviceWorker;
  const refreshActive = async () => {
    const v = await askVersion(sw.controller ?? reg.active);
    pwaStore.set((s) => ({ ...s, offlineReady: !!(sw.controller ?? reg.active), version: v }));
  };
  void refreshActive();
  sw.addEventListener('controllerchange', () => void refreshActive());

  // una actualización ya esperando (de una visita anterior)
  if (reg.waiting && sw.controller) void setWaiting(reg.waiting);
  reg.addEventListener('updatefound', () => {
    const w = reg.installing;
    w?.addEventListener('statechange', () => {
      // «installed» con controlador previo = versión nueva lista (no la primera instalación)
      if (w.state === 'installed' && sw.controller) void setWaiting(w);
    });
  });

  const check = () => void reg.update().catch(() => undefined);
  setInterval(check, UPDATE_CHECK_MS);
  document.addEventListener('visibilitychange', () => document.visibilityState === 'visible' && check());
}

let reloading = false;
/** Aplica la versión en espera: guarda todo, activa el SW nuevo y recarga una sola vez. */
export function applyUpdate() {
  const w = pwaStore.get().waiting;
  if (!w) return;
  flushAllStores();
  navigator.serviceWorker.addEventListener('controllerchange', () => {
    if (reloading) return;
    reloading = true;
    window.location.reload();
  });
  w.postMessage({ type: 'SKIP_WAITING' });
}
