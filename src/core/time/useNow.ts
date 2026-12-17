import { useEffect, useState } from 'react';
import { msToMidnight } from './useToday';

/**
 * Reloj reactivo. Se pausa solo cuando la pestaña está oculta (timers del navegador). Además se despierta justo a la
 * medianoche: quien deriva el día de este reloj (agua, día de misión) cambia de fecha en el acto, no hasta su
 * próximo tic.
 */
export function useNow(intervalMs = 1000): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = setInterval(() => setNow(new Date()), intervalMs);
    let mid: ReturnType<typeof setTimeout>;
    const armMidnight = () => {
      clearTimeout(mid);
      mid = setTimeout(() => {
        setNow(new Date());
        armMidnight();
      }, msToMidnight());
    };
    armMidnight();
    const onVis = () => {
      if (document.visibilityState !== 'visible') return;
      setNow(new Date());
      armMidnight();
    };
    document.addEventListener('visibilitychange', onVis);
    return () => {
      clearInterval(id);
      clearTimeout(mid);
      document.removeEventListener('visibilitychange', onVis);
    };
  }, [intervalMs]);
  return now;
}
