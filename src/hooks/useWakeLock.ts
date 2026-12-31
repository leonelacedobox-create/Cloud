import { useEffect } from 'react';

/** Mantiene la pantalla encendida mientras `enabled`, en navegadores que lo permiten. */
export function useWakeLock(enabled: boolean): void {
  useEffect(() => {
    if (!enabled || !('wakeLock' in navigator)) return;
    let sentinel: WakeLockSentinel | null = null;
    let cancelled = false;

    const request = async () => {
      if (document.visibilityState !== 'visible') return;
      try {
        const lock = await navigator.wakeLock.request('screen');
        if (cancelled) void lock.release();
        else sentinel = lock;
      } catch {
        // Denegado (p. ej. ahorro de batería): la app funciona igual sin él.
      }
    };
    void request();
    // El sistema lo libera al ocultar la app; hay que pedirlo de nuevo al volver.
    document.addEventListener('visibilitychange', request);
    return () => {
      cancelled = true;
      document.removeEventListener('visibilitychange', request);
      void sentinel?.release();
    };
  }, [enabled]);
}
