import { useEffect } from 'react';
import { inactivity, lastActivityTs, type Inactivity } from '@/core/discipline/inactivity';
import { useStore } from '@/core/storage/persisted';
import { useNow } from '@/core/time/useNow';
import { profileStore } from './profile';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { daysStore, getDay } from './days';
import { dayKey } from '@/core/time/dates';

/** Estado de actividad del operador (reloj de 1 min). null sin misión. */
export function useInactivity(): Inactivity | null {
  const profile = useStore(profileStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const now = useNow(60_000);
  // un día de recuperación declarado cuenta como actividad: no se apaga la pantalla por descansar con método
  const rec = getDay(useStore(daysStore), dayKey(now)).recovery?.at ?? null;
  if (!profile) return null;
  const last = lastActivityTs(runs, strength);
  return inactivity(last === null ? rec : rec === null ? last : Math.max(last, rec), Date.parse(profile.startDate), now.getTime());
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
