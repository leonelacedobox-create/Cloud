import { dec, int } from '@/core/format/number';
/**
 * Diagnóstico de un GPS que no anda: por qué y qué tocar, según el estado de la escucha, el permiso del navegador y la
 * plataforma. Puro: lo usan la tarjeta de señal antes de largar y la franja de la vista en carrera.
 */

export type PermState = 'granted' | 'prompt' | 'denied' | 'unknown';
export type Platform = 'ios' | 'android' | 'native' | 'other';
export type GpsIssueCode = 'insecure' | 'unsupported' | 'blocked' | 'denied' | 'off' | 'approx' | 'no-fix' | 'lost';

export interface GpsIssue {
  code: GpsIssueCode;
  title: string;
  steps: string[];
  /** tiene sentido «Reintentar» (sin HTTPS o sin GPS en el navegador, no) */
  retry: boolean;
}

export interface IssueInput {
  status: 'off' | 'acquiring' | 'weak' | 'locked' | 'denied' | 'unavailable' | 'insecure' | 'unsupported';
  perm: PermState;
  /** segundos desde la última lectura (null: ninguna todavía) */
  ageS: number | null;
  /** segundos buscando desde que se encendió (null: apagado) */
  searchingS: number | null;
  /** precisión de la última lectura, m */
  acc: number | null;
  running: boolean;
  platform: Platform;
}

/** Más de esto es ubicación aproximada (Android 12+ «aproximada», iPhone sin «Ubicación exacta»: 1–3 km). */
export const APPROX_M = 500;
/** Sin una sola lectura tras esto: el primer fijado ya debería haber llegado. */
export const NO_FIX_S = 45;
/** En carrera, sin lecturas desde hace esto: señal perdida. */
export const LOST_S = 15;

const APP_SETTINGS: Record<Platform, string> = {
  native: 'Mantené el ícono de la app → Información de la app → Permisos → Ubicación → «Permitir solo mientras se usa la app».',
  android: 'Chrome: tocá el candado junto a la dirección → Permisos → Ubicación → Permitir. App instalada: mantené el ícono → Información → Permisos → Ubicación.',
  ios: 'iPhone: Ajustes → Privacidad y seguridad → Localización → Safari (o Sitios web de Safari) → «Al usar la app».',
  other: 'En la configuración del sitio del navegador (ícono junto a la dirección), poné Ubicación en Permitir.',
};

const DEVICE_ON: Record<Platform, string> = {
  native: 'Bajá el panel rápido y encendé «Ubicación».',
  android: 'Bajá el panel rápido y encendé «Ubicación».',
  ios: 'Ajustes → Privacidad y seguridad → Localización: activada.',
  other: 'Encendé la ubicación del sistema.',
};

const PRECISE: Record<Platform, string> = {
  native: 'Información de la app → Permisos → Ubicación → activá «Usar ubicación precisa».',
  android: 'Chrome: candado → Permisos → Ubicación → «Precisa». Si no aparece: Ajustes del teléfono → Apps → Chrome → Permisos → Ubicación → «Usar ubicación precisa».',
  ios: 'Ajustes → Privacidad y seguridad → Localización → Safari (o la app) → activá «Ubicación exacta».',
  other: 'Activá la ubicación precisa del sistema para este navegador.',
};

const ACCURACY: Partial<Record<Platform, string>> = {
  native: 'Ajustes → Ubicación → Servicios de ubicación → «Precisión de la ubicación de Google»: activada.',
  android: 'Ajustes → Ubicación → Servicios de ubicación → «Precisión de la ubicación de Google»: activada.',
};

export function gpsIssue(i: IssueInput): GpsIssue | null {
  const p = i.platform;
  if (i.status === 'insecure')
    return { code: 'insecure', title: 'GPS bloqueado: falta HTTPS', steps: ['El navegador no da ubicación a páginas sin candado.', 'Abrí la app desde su dirección https:// (o instalá el APK).'], retry: false };
  if (i.status === 'unsupported')
    return { code: 'unsupported', title: 'Este navegador no da ubicación', steps: ['Usá Chrome en Android o Safari en iPhone.', 'O instalá el APK desde Ajustes → Instalación.'], retry: false };
  if (i.status === 'denied' && i.perm === 'denied')
    return {
      code: 'blocked',
      title: 'Ubicación bloqueada para la app',
      steps: [APP_SETTINGS[p], DEVICE_ON[p], 'Al habilitarla, la señal vuelve sola. Si no, tocá Reintentar.'],
      retry: true,
    };
  if (i.status === 'denied')
    return { code: 'denied', title: 'Permiso de ubicación rechazado', steps: ['Tocá Reintentar y elegí «Permitir» en el aviso del navegador.', `Si no aparece el aviso: ${APP_SETTINGS[p]}`], retry: true };
  if (i.status === 'unavailable')
    return {
      code: 'off',
      title: 'El teléfono no da ubicación',
      steps: [DEVICE_ON[p], ...(ACCURACY[p] ? [ACCURACY[p]] : []), 'Si ya está encendida: salí a cielo abierto, lejos de edificios, y tocá Reintentar.'],
      retry: true,
    };
  if (i.status === 'off') return null;
  if (i.running) {
    if (i.ageS === null || i.ageS > LOST_S)
      return { code: 'lost', title: 'Señal GPS perdida', steps: ['Seguí: el tiempo corre y la distancia vuelve a sumar al recuperar señal.', 'No dejes la app en segundo plano: el navegador corta el GPS.'], retry: false };
    return null;
  }
  if (i.acc !== null && i.acc >= APPROX_M && i.ageS !== null && i.ageS <= LOST_S)
    return { code: 'approx', title: `Ubicación aproximada · ±${i.acc >= 1000 ? `${dec(i.acc / 1000)} km` : `${int(i.acc)} m`}`, steps: [PRECISE[p], 'Con ubicación aproximada la distancia no se puede medir.'], retry: true };
  if (i.ageS === null && i.searchingS !== null && i.searchingS >= NO_FIX_S)
    return {
      code: 'no-fix',
      title: `Sin satélites hace ${i.searchingS} s`,
      steps: [
        'Salí a cielo abierto, lejos de edificios y techos.',
        'Quedate quieto un minuto: el primer fijado del día tarda más.',
        ...(ACCURACY[p] ? [ACCURACY[p]] : []),
        'Ahorro de batería del teléfono: apagado mientras corrés.',
      ],
      retry: true,
    };
  return null;
}

/** Plataforma según el navegador (para dar los pasos correctos). */
export function detectPlatform(nav: { userAgent: string; platform?: string; maxTouchPoints?: number } | undefined, native: boolean): Platform {
  if (native) return 'native';
  if (!nav) return 'other';
  if (/iPhone|iPad|iPod/.test(nav.userAgent) || (nav.platform === 'MacIntel' && (nav.maxTouchPoints ?? 0) > 1)) return 'ios';
  if (/Android/i.test(nav.userAgent)) return 'android';
  return 'other';
}

/** Texto corto del permiso (para diagnóstico). */
export const PERM_LABEL: Record<PermState, string> = { granted: 'Concedido', prompt: 'Se pedirá', denied: 'Bloqueado', unknown: '—' };
