import { useEffect, useState } from 'react';

export type WakeState = 'off' | 'on' | 'unsupported' | 'error';

export const wakeLockSupported = () => typeof navigator !== 'undefined' && 'wakeLock' in navigator;

/**
 * Mantiene la pantalla encendida mientras `enabled`. El navegador suelta el lock
 * al ocultar la pestaña: se vuelve a pedir al regresar.
 */
export function useWakeLock(enabled: boolean): WakeState {
  const [state, setState] = useState<WakeState>(wakeLockSupported() ? 'off' : 'unsupported');

  useEffect(() => {
    if (!enabled || !wakeLockSupported()) {
      setState(wakeLockSupported() ? 'off' : 'unsupported');
      return;
    }
    let sentinel: WakeLockSentinel | null = null;
    let alive = true;

    const request = async () => {
      if (document.visibilityState !== 'visible') return;
      try {
        sentinel = await navigator.wakeLock.request('screen');
        if (!alive) {
          void sentinel.release();
          return;
        }
        setState('on');
        sentinel.addEventListener('release', () => alive && setState('off'));
      } catch {
        if (alive) setState('error');
      }
    };
    const onVis = () => {
      if (document.visibilityState === 'visible' && (!sentinel || sentinel.released)) void request();
    };

    void request();
    document.addEventListener('visibilitychange', onVis);
    return () => {
      alive = false;
      document.removeEventListener('visibilitychange', onVis);
      void sentinel?.release().catch(() => undefined);
    };
  }, [enabled]);

  return state;
}
