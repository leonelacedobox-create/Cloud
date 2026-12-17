import { useEffect } from 'react';
import { inactivity, lastActivityTs, type Inactivity } from '@/core/discipline/inactivity';
import { useStore } from '@/core/storage/persisted';
import { useNow } from '@/core/time/useNow';
import { profileStore } from './profile';
import { runsStore } from './runs';
import { strengthStore } from './strength';

/** Estado de actividad del operador (reloj de 1 min). null sin misión. */
export function useInactivity(): Inactivity | null {
  const profile = useStore(profileStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const now = useNow(60_000);
  if (!profile) return null;
  return inactivity(lastActivityTs(runs, strength), Date.parse(profile.startDate), now.getTime());
}

/** Inactivo: toda la app cambia de estado visual (html[data-inactive]). Montar una vez. */
export function useInactiveMark(i: Inactivity | null) {
  const on = i?.state === 'inactive';
  useEffect(() => {
    const root = document.documentElement;
    if (on) root.dataset.inactive = '';
    else delete root.dataset.inactive;
    return () => {
      delete root.dataset.inactive;
    };
  }, [on]);
}
