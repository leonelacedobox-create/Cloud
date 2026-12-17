import { useMemo } from 'react';
import { useStore } from '@/core/storage/persisted';
import { loadSeries, loadStatus } from '@/core/training/load';
import { dayKey } from '@/core/time/dates';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { workoutsStore } from './workouts';

/** Carga aguda (7 días) contra crónica (promedio semanal de 28) y días seguidos sin descanso. */
export function useLoadStatus(today = dayKey()) {
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const workouts = useStore(workoutsStore);
  return useMemo(() => loadStatus(loadSeries({ runs, strength, workouts }, today)), [runs, strength, workouts, today]);
}
