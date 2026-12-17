/** Menos movimiento: lo pidió el sistema (accesibilidad) o se apagaron las animaciones en Ajustes (html[data-motion=off]). */
export const prefersReducedMotion = (): boolean =>
  (typeof document !== 'undefined' && document.documentElement.dataset.motion === 'off') ||
  (typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
