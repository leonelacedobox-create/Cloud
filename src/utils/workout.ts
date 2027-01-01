import type { ActiveWorkout, Routine, WorkoutItem, WorkoutSession, WorkoutSetLog } from '../types/gym';
import { createId } from './id';

/** Reglas del entrenamiento activo: funciones puras, sin voz ni almacenamiento. */

export const isItemDone = (item: WorkoutItem): boolean => item.logs.every((log) => log.completed);

export function startWorkout(routine: Routine, now: number): ActiveWorkout {
  return {
    session: {
      id: createId(),
      date: new Date(now).toISOString(),
      name: routine.name,
      routineId: routine.id,
      items: routine.items.map(({ id, ...item }) => ({
        ...item,
        routineItemId: id,
        logs: Array.from({ length: item.targetSets }, (_, i) => ({
          setNumber: i + 1,
          weight: item.targetWeight,
          reps: item.targetReps,
          completed: false,
        })),
      })),
    },
    itemIndex: 0,
    rest: null,
  };
}

export function currentStep(active: ActiveWorkout): { item: WorkoutItem; log: WorkoutSetLog } | null {
  const item = active.session.items[active.itemIndex];
  const log = item?.logs.find((entry) => !entry.completed);
  return item && log ? { item, log } : null;
}

/** Siguiente ejercicio pendiente. Da la vuelta, así vuelven los que se dejaron para después. */
export function nextPendingIndex({ session, itemIndex }: ActiveWorkout): number | null {
  const { length } = session.items;
  for (let step = 1; step < length; step++) {
    const index = (itemIndex + step) % length;
    if (!isItemDone(session.items[index]!)) return index;
  }
  return null;
}

function updateCurrentLogs(
  active: ActiveWorkout,
  update: (log: WorkoutSetLog) => WorkoutSetLog,
): WorkoutSession {
  return {
    ...active.session,
    items: active.session.items.map((item, i) =>
      i === active.itemIndex ? { ...item, logs: item.logs.map(update) } : item,
    ),
  };
}

export interface CompletedSet {
  active: ActiveWorkout;
  outcome: 'next-set' | 'next-machine' | 'finished';
}

export function completeSet(active: ActiveWorkout, now: number): CompletedSet {
  const step = currentStep(active);
  if (!step || active.rest) return { active, outcome: 'next-set' };

  // Con cronómetro se anotan los minutos hechos, aunque se corte antes de tiempo.
  const { cardio } = active;
  const reps = cardio
    ? Math.max(1, Math.round((cardio.totalSeconds - remainingSeconds(cardio.endsAt, now)) / 60))
    : step.log.reps;
  const session = updateCurrentLogs(active, (log) =>
    log.setNumber === step.log.setNumber ? { ...log, reps, completed: true } : log,
  );
  const updated: ActiveWorkout = {
    ...active,
    session,
    cardio: null,
    lastCompleted: {
      itemIndex: active.itemIndex,
      setNumber: step.log.setNumber,
      reps: step.log.reps,
    },
  };
  const changesMachine = isItemDone(session.items[active.itemIndex]!);
  const nextIndex = changesMachine ? nextPendingIndex(updated) : active.itemIndex;
  if (nextIndex === null) return { active: updated, outcome: 'finished' };

  const { restSeconds } = step.item;
  return {
    active: {
      ...updated,
      itemIndex: nextIndex,
      rest:
        restSeconds > 0
          ? { endsAt: now + restSeconds * 1000, totalSeconds: restSeconds, changesMachine }
          : null,
    },
    outcome: changesMachine ? 'next-machine' : 'next-set',
  };
}

/** Arranca la cuenta atrás de la serie de cardio actual. */
export function startCardio(active: ActiveWorkout, now: number): ActiveWorkout {
  const step = currentStep(active);
  if (!step || active.rest) return active;
  const totalSeconds = step.log.reps * 60;
  return { ...active, cardio: { endsAt: now + totalSeconds * 1000, totalSeconds } };
}

/** Vuelve a dejar pendiente la última serie completada (toque accidental). */
export function undoSet(active: ActiveWorkout): ActiveWorkout {
  const last = active.lastCompleted;
  if (!last) return active;
  const target = { ...active, itemIndex: last.itemIndex };
  return {
    ...target,
    rest: null,
    cardio: null,
    lastCompleted: null,
    session: updateCurrentLogs(target, (log) =>
      log.setNumber === last.setNumber ? { ...log, reps: last.reps, completed: false } : log,
    ),
  };
}

/** Cambia peso o repeticiones de la serie actual y de las que quedan en este ejercicio. */
export function adjustSet(
  active: ActiveWorkout,
  change: Partial<Pick<WorkoutSetLog, 'weight' | 'reps'>>,
): ActiveWorkout {
  return {
    ...active,
    session: updateCurrentLogs(active, (log) => (log.completed ? log : { ...log, ...change })),
  };
}

/** Cambia el descanso del ejercicio actual para las series que quedan. */
export function adjustRest(active: ActiveWorkout, restSeconds: number): ActiveWorkout {
  return {
    ...active,
    session: {
      ...active.session,
      items: active.session.items.map((item, i) =>
        i === active.itemIndex ? { ...item, restSeconds } : item,
      ),
    },
  };
}

export const remainingSeconds = (endsAt: number, now: number): number =>
  Math.max(0, Math.ceil((endsAt - now) / 1000));

export function extendRest(active: ActiveWorkout, seconds: number, now: number): ActiveWorkout {
  if (!active.rest) return active;
  const endsAt = Math.max(now, active.rest.endsAt + seconds * 1000);
  return {
    ...active,
    rest: {
      ...active.rest,
      endsAt,
      totalSeconds: Math.max(active.rest.totalSeconds, remainingSeconds(endsAt, now)),
    },
  };
}

export function sessionStats(session: WorkoutSession) {
  const logs = session.items.flatMap((item) => item.logs);
  return { completed: logs.filter((log) => log.completed).length, total: logs.length };
}
