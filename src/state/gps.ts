import type { GeoFix } from '@/core/gps/types';
import { gpsReadiness, nextStreak } from '@/core/gps/readiness';
import { detectPlatform, gpsIssue, type GpsIssue, type PermState, type Platform } from '@/core/gps/issue';
import { isNativeApp } from '@/core/device/displayMode';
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
  /** permiso de ubicación según el navegador (sin disparar el diálogo) */
  perm: PermState;
  /** cuándo se encendió (ms; null apagado): para «sin satélites hace X s» */
  since: number | null;
}

/** Precisión aceptable para correr. */
export const GOOD_ACCURACY_M = 25;

export const gpsStore = createStore<GpsState>({ status: 'off', last: null, fixes: 0, streak: 0, error: null, perm: 'unknown', since: null });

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
      gpsStore.set((s) => ({ ...s, status: statusFor(f), last: f, fixes: s.fixes + 1, streak: nextStreak(s.streak, f.acc), error: null, perm: 'granted' }));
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
  gpsStore.set((s) => ({ ...s, status: s.last ? statusFor(s.last) : 'acquiring', error: null, since: Date.now() }));
  startWatch();
}

/** Sin GPS posible: no se puede medir una carrera (sí intervalos, que van por tiempo). */
export const gpsBlocked = (st: GpsStatus) => st === 'denied' || st === 'insecure' || st === 'unsupported';

/**
 * Al volver a la app (por ejemplo, de los ajustes del teléfono): si la ubicación estaba apagada o el permiso negado,
 * se reintenta solo. Con el permiso bloqueado el navegador responde al instante sin preguntar: no molesta.
 */
const onVisible = () => {
  if (document.visibilityState !== 'visible') return;
  const { status: st, perm } = gpsStore.get();
  // rechazado con el permiso todavía «a preguntar»: no se insiste con el diálogo cada vez que se vuelve
  if (st === 'unavailable' || (st === 'denied' && perm !== 'prompt')) retryGps();
  else checkStall();
};

/** Escucha el permiso de ubicación (Chrome y Safari recientes): habilitarlo en ajustes rearma el GPS sin tocar nada. */
let permStatus: PermissionStatus | null = null;
let permGen = 0;
function onPermChange(this: PermissionStatus) {
  const perm = this.state as PermState;
  const was = gpsStore.get();
  gpsStore.set((s) => ({ ...s, perm }));
  if (perm === 'granted' && (was.status === 'denied' || was.status === 'unavailable')) retryGps();
  else if (perm === 'denied' && stop) gpsStore.set((s) => ({ ...s, status: 'denied', error: 'denied', streak: 0 }));
}
function watchPermission() {
  const gen = ++permGen;
  let q: Promise<PermissionStatus> | undefined;
  try {
    q = navigator.permissions?.query({ name: 'geolocation' });
  } catch {
    q = undefined;
  }
  if (!q) return;
  q.then((ps) => {
    if (gen !== permGen || !stop) return; // se apagó mientras tanto
    permStatus = ps;
    gpsStore.set((s) => ({ ...s, perm: ps.state as PermState }));
    ps.addEventListener('change', onPermChange);
  }).catch(() => undefined);
}
function unwatchPermission() {
  permGen++;
  permStatus?.removeEventListener('change', onPermChange);
  permStatus = null;
}

/** Enciende el GPS (con conteo de referencias: varias pantallas pueden pedirlo). */
export function acquireGps(): () => void {
  users++;
  if (!stop) {
    const sup = gpsSupport();
    if (sup !== 'ok') {
      gpsStore.set((s) => ({ ...s, status: sup }));
    } else {
      gpsStore.set((s) => ({ ...s, status: s.last ? s.status : 'acquiring', error: null, since: Date.now() }));
      delivered = false;
      startWatch();
      watchPermission();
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
      unwatchPermission();
      gpsStore.set((s) => ({ ...s, status: 'off', streak: 0, since: null }));
    }
  };
}

/** Veredicto «¿largo ya?» en vivo (se recalcula cada segundo por la edad de la lectura). */
export function readinessOf(s: GpsState, now: number) {
  const on = s.status !== 'off' && !gpsBlocked(s.status);
  const ageS = s.last ? Math.max(0, Math.round((now - s.last.t) / 1000)) : null;
  return gpsReadiness({ on, acc: s.last?.acc ?? null, ageS, streak: s.streak });
}

/** Plataforma para los pasos de ayuda (Android, iPhone, APK). */
export const gpsPlatform = (): Platform => detectPlatform(typeof navigator === 'undefined' ? undefined : navigator, isNativeApp());

/** Qué le pasa al GPS ahora y qué tocar (null: nada que reportar). */
export function issueOf(s: GpsState, now: number, running: boolean): GpsIssue | null {
  const sec = (ms: number) => Math.max(0, Math.round(ms / 1000));
  return gpsIssue({
    status: s.status,
    perm: s.perm,
    ageS: s.last ? sec(now - s.last.t) : null,
    searchingS: s.since === null ? null : sec(now - s.since),
    acc: s.last?.acc ?? null,
    running,
    platform: gpsPlatform(),
  });
}
