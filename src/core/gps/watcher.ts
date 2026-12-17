import { fromPosition, type GeoFix } from './types';

export type GpsSupport = 'ok' | 'unsupported' | 'insecure';

/** El GPS del navegador exige HTTPS (o localhost). */
export function gpsSupport(): GpsSupport {
  if (typeof navigator === 'undefined' || !('geolocation' in navigator)) return 'unsupported';
  if (typeof window !== 'undefined' && window.isSecureContext === false) return 'insecure';
  return 'ok';
}

export type GpsErrorKind = 'denied' | 'unavailable' | 'timeout';

export function errorKind(e: GeolocationPositionError): GpsErrorKind {
  if (e.code === e.PERMISSION_DENIED) return 'denied';
  if (e.code === e.TIMEOUT) return 'timeout';
  return 'unavailable';
}

export interface WatchOptions {
  highAccuracy: boolean;
}

/** Inicia watchPosition. Devuelve la función para detenerlo. */
export function watchGps(onFix: (f: GeoFix) => void, onError: (k: GpsErrorKind) => void, opts: WatchOptions = { highAccuracy: true }): () => void {
  const id = navigator.geolocation.watchPosition(
    (p) => onFix(fromPosition(p)),
    (e) => onError(errorKind(e)),
    { enableHighAccuracy: opts.highAccuracy, maximumAge: 0, timeout: 20_000 },
  );
  return () => navigator.geolocation.clearWatch(id);
}

/** Estado del permiso sin disparar el diálogo (si el navegador lo soporta). */
export async function permissionState(): Promise<PermissionState | 'unknown'> {
  try {
    const r = await navigator.permissions.query({ name: 'geolocation' });
    return r.state;
  } catch {
    return 'unknown';
  }
}
