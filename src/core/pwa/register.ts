/** Registra el service worker (sólo en producción: en dev rompería el HMR). */
export function registerServiceWorker(onReady?: (reg: ServiceWorkerRegistration) => void): void {
  if (!import.meta.env.PROD || typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return;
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
