import type { RunRecord } from '@/core/run/record';
import { useStore } from '@/core/storage/persisted';
import { strengthDay, type StrengthDay, type StrengthSet } from '@/core/strength/strength';
import { onDate } from '@/core/time/byDate';
import { dayKey, type DayKey } from '@/core/time/dates';
import { runsStore } from './runs';
import { strengthStore } from './strength';

export interface DayActivity {
  /** kcal totales: carreras + fuerza */
  kcal: number;
  km: number;
  runs: number;
  /** minutos de carrera */
  minutes: number;
  strength: StrengthDay;
}

/**
 * Actividad del día. Punto único de integración: carreras y fuerza
 * alimentan el presupuesto calórico, la racha y el checklist.
 */
export function activityOn(day: DayKey, runs: readonly RunRecord[], strength: readonly StrengthSet[] = []): DayActivity {
  let kcal = 0;
  let m = 0;
  let n = 0;
  let ms = 0;
  for (const r of onDate(runs, day)) {
    kcal += r.kcal;
    m += r.distanceM;
    ms += r.durationMs;
    n++;
  }
  const st = strengthDay(strength, day);
  return { kcal: kcal + st.kcal, km: m / 1000, runs: n, minutes: ms / 60_000, strength: st };
}

export function useActivity(day: DayKey = dayKey()): DayActivity {
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  return activityOn(day, runs, strength);
}
