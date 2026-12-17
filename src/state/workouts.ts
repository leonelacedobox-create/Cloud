import { STORAGE_KEYS } from '@/config/app';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import { parseWorkout, WORKOUT_SAVE_MIN_S, type Workout } from '@/core/training/workout';
import { dayKey } from '@/core/time/dates';

/** Sesiones complementarias (rutinas, HIIT, calentar, enfriar, descanso activo, pruebas). */
export const workoutsStore = createPersistedStore<Workout[]>({
  key: STORAGE_KEYS.workouts,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parseWorkout).filter((w): w is Workout => w !== null) : null),
});

/** Guarda una sesión. Menos de un minuto no cuenta: devuelve null. */
export function logWorkout(w: Omit<Workout, 'id' | 'date' | 'ts'> & { ts?: number }): Workout | null {
  if (w.totalS < WORKOUT_SAVE_MIN_S) return null;
  const ts = w.ts ?? Date.now();
  const rec: Workout = { ...w, id: uid(), ts, date: dayKey(new Date(ts)), kcal: Math.round(w.kcal * 10) / 10 };
  workoutsStore.set((l) => [...l, rec]);
  return rec;
}

export const deleteWorkout = (id: string) => workoutsStore.set((l) => l.filter((w) => w.id !== id));
