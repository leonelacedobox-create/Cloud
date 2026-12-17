/** true dentro de la app Android (Capacitor): los archivos vienen del APK y ya está instalada. */
export function isNativeApp(): boolean {
  if (typeof window === 'undefined') return false;
  const cap = (window as Window & { Capacitor?: { isNativePlatform?: () => boolean } }).Capacitor;
  return cap?.isNativePlatform?.() === true;
}

/** true si la app corre instalada (pantalla de inicio o APK) y no en pestaña del navegador. */
export function isStandalone(): boolean {
  if (isNativeApp()) return true;
  const iosStandalone = (navigator as Navigator & { standalone?: boolean }).standalone === true;
  return iosStandalone || window.matchMedia('(display-mode: standalone)').matches;
}
