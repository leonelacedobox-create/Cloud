import type { GeoFix } from '@/core/gps/types';
import { gpsSupport, watchGps, type GpsErrorKind } from '@/core/gps/watcher';
import { createStore } from '@/core/store/store';

export type GpsStatus = 'off' | 'acquiring' | 'weak' | 'locked' | 'denied' | 'unavailable' | 'insecure' | 'unsupported';

export interface GpsState {
  status: GpsStatus;
  last: GeoFix | null;
  fixes: number;
  error: GpsErrorKind | null;
}

/** Precisión aceptable para correr. */
export const GOOD_ACCURACY_M = 25;

export const gpsStore = createStore<GpsState>({ status: 'off', last: null, fixes: 0, error: null });

type FixListener = (f: GeoFix) => void;
const fixListeners = new Set<FixListener>();
/** Suscripción a cada lectura cruda (la usa el motor de carrera). */
export const onFix = (fn: FixListener) => (fixListeners.add(fn), () => void fixListeners.delete(fn));

let stop: (() => void) | null = null;
let users = 0;

export const statusFor = (f: GeoFix): GpsStatus => (f.acc <= GOOD_ACCURACY_M ? 'locked' : 'weak');

/** Enciende el GPS (con conteo de referencias: varias pantallas pueden pedirlo). */
export function acquireGps(): () => void {
  users++;
  if (!stop) {
    const sup = gpsSupport();
    if (sup !== 'ok') {
      gpsStore.set((s) => ({ ...s, status: sup }));
    } else {
      gpsStore.set((s) => ({ ...s, status: s.last ? s.status : 'acquiring', error: null }));
      stop = watchGps(
        (f) => {
          gpsStore.set((s) => ({ status: statusFor(f), last: f, fixes: s.fixes + 1, error: null }));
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
  }
  let released = false;
  return () => {
    if (released) return;
    released = true;
    users = Math.max(0, users - 1);
    if (users === 0 && stop) {
      stop();
      stop = null;
      gpsStore.set((s) => ({ ...s, status: 'off' }));
    }
  };
}
