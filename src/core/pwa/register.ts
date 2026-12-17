import { isNativeApp } from '@/core/device/displayMode';

/**
 * Registra el service worker (sólo en producción: en dev rompería el HMR). En la app Android no: los archivos ya
 * vienen dentro del APK y una caché propia mostraría la versión vieja después de actualizarla.
 */
export function registerServiceWorker(onReady?: (reg: ServiceWorkerRegistration) => void): void {
  if (!import.meta.env.PROD || typeof navigator === 'undefined' || !('serviceWorker' in navigator) || isNativeApp()) return;
  const go = () =>
    navigator.serviceWorker
      .register('./sw.js', { scope: './' })
      .then((reg) => {
        // algunos entornos (SW bloqueado por política) resuelven sin registro
        if (reg) onReady?.(reg);
      })
      .catch(() => {
        /* sin SW: la app funciona igual, sólo que sin modo offline */
      });
  if (document.readyState === 'complete') go();
  else window.addEventListener('load', go, { once: true });
}
