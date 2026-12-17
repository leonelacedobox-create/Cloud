import { useEffect, useState } from 'react';
import { dayKey, type DayKey } from './dates';

/** Milisegundos hasta la próxima medianoche local (+50 ms de margen). Respeta cambios de horario. */
export function msToMidnight(now: Date = new Date()): number {
  const next = new Date(now);
  next.setHours(24, 0, 0, 50);
  return next.getTime() - now.getTime();
}

/**
 * El día de hoy, que cambia justo a la medianoche con la app abierta (no hasta un minuto después) y se revisa al
 * volver a la app: en segundo plano el teléfono congela los timers.
 */
export function useToday(): DayKey {
  const [day, setDay] = useState(() => dayKey());
  useEffect(() => {
    let t: ReturnType<typeof setTimeout>;
    const arm = () => {
      clearTimeout(t);
      t = setTimeout(() => {
        setDay(dayKey());
        arm();
      }, msToMidnight());
    };
    const onVis = () => {
      if (document.visibilityState !== 'visible') return;
      setDay(dayKey());
      arm();
    };
    arm();
    document.addEventListener('visibilitychange', onVis);
    return () => {
      clearTimeout(t);
      document.removeEventListener('visibilitychange', onVis);
    };
  }, []);
  return day;
}
