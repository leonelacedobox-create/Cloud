import type { RunRecord } from '@/core/run/record';
import { useStore } from '@/core/storage/persisted';
import { strengthDay, type StrengthDay, type StrengthSet } from '@/core/strength/strength';
import { onDate } from '@/core/time/byDate';
import { dayKey, type DayKey } from '@/core/time/dates';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { workoutDay, type Workout, type WorkoutDay } from '@/core/training/workout';
import { workoutsStore } from './workouts';

export interface DayActivity {
  /** kcal totales: carreras + fuerza */
  kcal: number;
  km: number;
  runs: number;
  /** minutos de carrera */
  minutes: number;
  strength: StrengthDay;
  /** rutinas, HIIT, calentar, enfriar */
  workouts: WorkoutDay;
}

/**
 * Actividad del día. Punto único de integración: carreras, fuerza y sesiones
 * alimentan el presupuesto calórico, la racha y el checklist.
 */
export function activityOn(day: DayKey, runs: readonly RunRecord[], strength: readonly StrengthSet[] = [], workouts: readonly Workout[] = []): DayActivity {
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
  const wk = workoutDay(workouts, day);
  return { kcal: kcal + st.kcal + wk.kcal, km: m / 1000, runs: n, minutes: ms / 60_000, strength: st, workouts: wk };
}

export function useActivity(day: DayKey = dayKey()): DayActivity {
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const workouts = useStore(workoutsStore);
  return activityOn(day, runs, strength, workouts);
}
