import type { GeoFix } from '@/core/gps/types';
import { gpsReadiness, nextStreak } from '@/core/gps/readiness';
import { gpsSupport, watchGps, type GpsErrorKind } from '@/core/gps/watcher';
import { createStore } from '@/core/store/store';

export type GpsStatus = 'off' | 'acquiring' | 'weak' | 'locked' | 'denied' | 'unavailable' | 'insecure' | 'unsupported';

export interface GpsState {
  status: GpsStatus;
  last: GeoFix | null;
  fixes: number;
  /** Lecturas buenas seguidas (para el «listo para largar»). */
  streak: number;
  error: GpsErrorKind | null;
}

/** Precisión aceptable para correr. */
export const GOOD_ACCURACY_M = 25;

export const gpsStore = createStore<GpsState>({ status: 'off', last: null, fixes: 0, streak: 0, error: null });

type FixListener = (f: GeoFix) => void;
const fixListeners = new Set<FixListener>();
/** Suscripción a cada lectura cruda (la usa el motor de carrera). */
export const onFix = (fn: FixListener) => (fixListeners.add(fn), () => void fixListeners.delete(fn));

let stop: (() => void) | null = null;
let users = 0;

export const statusFor = (f: GeoFix): GpsStatus => (f.acc <= GOOD_ACCURACY_M ? 'locked' : 'weak');

/**
 * Perro guardián: si con la app visible pasan STALL_MS sin una sola lectura, se rearma watchPosition. Chrome en
 * Android puede dejar de entregar lecturas tras volver de segundo plano, y Safari tras bloquear la pantalla. Antes
 * quedaba «sin señal» hasta salir y volver a la pantalla, cosa imposible en plena carrera.
 */
export const STALL_MS = 25_000;
export const WATCHDOG_EVERY_MS = 5_000;
let lastRx = 0;
/**
 * Hubo al menos una lectura desde que se encendió. Antes de la primera no se rearma: un arranque en frío puede
 * tardar más de 25 s en fijar y el diálogo de permiso puede seguir abierto; reiniciar ahí sólo lo demoraría.
 */
let delivered = false;
let watchdog: ReturnType<typeof setInterval> | null = null;
/** Rearmados en esta sesión (diagnóstico y tests). */
export let gpsRestarts = 0;

function startWatch() {
  lastRx = Date.now();
  stop = watchGps(
    (f) => {
      lastRx = Date.now();
      delivered = true;
      gpsStore.set((s) => ({ status: statusFor(f), last: f, fixes: s.fixes + 1, streak: nextStreak(s.streak, f.acc), error: null }));
      fixListeners.forEach((l) => l(f));
    },
    (k) =>
      gpsStore.set((s) => ({
        ...s,
        error: k,
        status: k === 'denied' ? 'denied' : k === 'timeout' ? (s.last ? s.status : 'acquiring') : 'unavailable',
      })),
  );
}

/**
 * Rearma si está trabado. Nunca antes de la primera lectura, con el permiso denegado (no se insiste) ni con la app
 * oculta (ahí no hay lecturas).
 */
export function checkStall(now = Date.now()): boolean {
  if (!stop || !delivered || gpsStore.get().status === 'denied') return false;
  if (typeof document !== 'undefined' && document.visibilityState !== 'visible') return false;
  if (now - lastRx < STALL_MS) return false;
  stop();
  gpsRestarts++;
  startWatch();
  return true;
}

/** Reintento a mano (después de habilitar la ubicación en los ajustes): rearma la escucha sin recargar la app. */
export function retryGps(): void {
  if (!stop) return;
  stop();
  gpsStore.set((s) => ({ ...s, status: s.last ? statusFor(s.last) : 'acquiring', error: null }));
  startWatch();
}

/** Sin GPS posible: no se puede medir una carrera (sí intervalos, que van por tiempo). */
export const gpsBlocked = (st: GpsStatus) => st === 'denied' || st === 'insecure' || st === 'unsupported';

const onVisible = () => {
  if (document.visibilityState === 'visible') checkStall();
};

/** Enciende el GPS (con conteo de referencias: varias pantallas pueden pedirlo). */
export function acquireGps(): () => void {
  users++;
  if (!stop) {
    const sup = gpsSupport();
    if (sup !== 'ok') {
      gpsStore.set((s) => ({ ...s, status: sup }));
    } else {
      gpsStore.set((s) => ({ ...s, status: s.last ? s.status : 'acquiring', error: null }));
      delivered = false;
      startWatch();
      watchdog = setInterval(() => checkStall(), WATCHDOG_EVERY_MS);
      document.addEventListener('visibilitychange', onVisible);
    }
  }
  let released = false;
  return () => {
    if (released) return;
    released = true;
    users = Math.max(0, users - 1);
    if (users === 0 && stop) {
      stop();
      stop = null;
      if (watchdog !== null) clearInterval(watchdog);
      watchdog = null;
      document.removeEventListener('visibilitychange', onVisible);
      gpsStore.set((s) => ({ ...s, status: 'off', streak: 0 }));
    }
  };
}

/** Veredicto «¿largo ya?» en vivo (se recalcula cada segundo por la edad de la lectura). */
export function readinessOf(s: GpsState, now: number) {
  const on = s.status !== 'off' && !gpsBlocked(s.status);
  const ageS = s.last ? Math.max(0, Math.round((now - s.last.t) / 1000)) : null;
  return gpsReadiness({ on, acc: s.last?.acc ?? null, ageS, streak: s.streak });
}
