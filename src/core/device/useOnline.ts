import { useSyncExternalStore } from 'react';

const sub = (cb: () => void) => {
  window.addEventListener('online', cb);
  window.addEventListener('offline', cb);
  return () => {
    window.removeEventListener('online', cb);
    window.removeEventListener('offline', cb);
  };
};

/** Conectividad según el navegador (true = hay red o no se sabe). */
export const useOnline = (): boolean =>
  useSyncExternalStore(
    sub,
    () => navigator.onLine,
    () => true,
  );
