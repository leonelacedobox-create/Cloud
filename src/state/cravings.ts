import { STORAGE_KEYS } from '@/config/app';
import { parseCravings, type CravingOutcome, type CravingState } from '@/core/discipline/craving';
import { createPersistedStore } from '@/core/storage/persisted';
import { notify } from './notify';

export const cravingsStore = createPersistedStore<CravingState>({
  key: STORAGE_KEYS.cravings,
  version: 1,
  initial: { active: null, log: [] },
  parse: parseCravings,
});

export const startCraving = () => cravingsStore.set((s) => (s.active ? s : { ...s, active: Date.now() }));
export const abortCraving = () => cravingsStore.set((s) => ({ ...s, active: null }));
export function endCraving(outcome: CravingOutcome) {
  cravingsStore.set((s) => ({ active: null, log: [...s.log, { ts: Date.now(), outcome }].slice(-500) }));
  notify(
    outcome === 'resisted'
      ? { log: true, tone: 'ok', title: 'Antojo derrotado', body: 'Un punto para vos. Cero para la excusa.' }
      : { log: true, tone: 'alert', title: 'Cediste', body: 'Registralo en el presupuesto. Sin mentir.' },
  );
}
