import { useEffect } from 'react';
import { weighStatus, type WeighStatus } from '@/core/mission/weighIn';
import { useStore } from '@/core/storage/persisted';
import { useNow } from '@/core/time/useNow';
import { notify } from './notify';
import { profileStore } from './profile';
import { settingsStore } from './settings';
import { markWeighAlerted, uiStore } from './ui';
import { latestEntry, weightsStore } from './weights';

/** Estado del pesaje de hoy, con reloj de 30 s. */
export function useWeighStatus(): WeighStatus {
  const { weighAt } = useStore(settingsStore);
  const weights = useStore(weightsStore);
  const now = useNow(30_000);
  return weighStatus(now, weighAt, latestEntry(weights)?.date ?? null);
}

/** Alerta diaria: una vez por día, cuando pasa la hora sin pesaje. Montar una sola vez (App). */
export function useWeighAlert() {
  const s = useWeighStatus();
  const { weighAlert } = useStore(settingsStore);
  const { weighAlerted } = useStore(uiStore);
  const profile = useStore(profileStore);
  const fire = !!profile && weighAlert && s.state === 'due' && weighAlerted !== s.day;
  useEffect(() => {
    if (!fire) return;
    markWeighAlerted(s.day);
    // sin toque previo el navegador bloquea sonido y vibración: el aviso sale mudo
    const touched = (navigator as Navigator & { userActivation?: { hasBeenActive: boolean } }).userActivation?.hasBeenActive ?? false;
    notify({
      key: 'weigh',
      tone: 'alert',
      log: true,
      quiet: !touched,
      ms: 12_000,
      title: 'Hora de pesarte',
      body: 'Subite a la balanza ahora. Sin pesaje no hay datos; sin datos no hay misión.',
    });
  }, [fire, s.day]);
}
