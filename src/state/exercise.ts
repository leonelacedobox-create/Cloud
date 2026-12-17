import type { RunRecord } from '@/core/run/record';
import { useStore } from '@/core/storage/persisted';
import { dayKey, type DayKey } from '@/core/time/dates';
import { runsStore } from './runs';

export interface DayActivity {
  kcal: number;
  km: number;
  runs: number;
  /** minutos activos */
  minutes: number;
}

/**
 * Actividad del día. Punto único de integración: carreras (y fuerza desde 0.0.46)
 * alimentan el presupuesto calórico, la racha y el checklist.
 */
export function activityOn(day: DayKey, runs: readonly RunRecord[]): DayActivity {
  let kcal = 0;
  let m = 0;
  let n = 0;
  let ms = 0;
  for (const r of runs) {
    if (r.date !== day) continue;
    kcal += r.kcal;
    m += r.distanceM;
    ms += r.durationMs;
    n++;
  }
  return { kcal, km: m / 1000, runs: n, minutes: ms / 60_000 };
}

export function useActivity(day: DayKey = dayKey()): DayActivity {
  const runs = useStore(runsStore);
  return activityOn(day, runs);
}
