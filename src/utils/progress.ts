import type { Routine, WorkoutSession, WorkoutSetLog } from '../types/gym';

/** Consultas sobre el historial: última vez, récords y evolución. */

/** En estas máquinas el peso es ayuda: subirlo no es progresar. */
const ASSISTED_MACHINES = new Set(['fondos-asistidos']);

const completedLogs = (session: WorkoutSession, machineId: string): WorkoutSetLog[] =>
  session.items
    .filter((item) => item.machineId === machineId)
    .flatMap((item) => item.logs.filter((log) => log.completed));

/** Series de la última sesión en la que se usó la máquina. `sessions`: de más nueva a más antigua. */
export function lastLogs(sessions: WorkoutSession[], machineId: string): WorkoutSetLog[] {
  for (const session of sessions) {
    const logs = completedLogs(session, machineId);
    if (logs.length > 0) return logs;
  }
  return [];
}

export interface ProgressPoint {
  sessionId: string;
  date: string;
  /** Serie más pesada del día; a igual peso, la de más repeticiones. */
  weight: number;
  reps: number;
}

/** Mejor serie de cada sesión, de la más antigua a la más nueva. */
export function machineProgress(sessions: WorkoutSession[], machineId: string): ProgressPoint[] {
  return sessions
    .flatMap((session) => {
      const logs = completedLogs(session, machineId);
      if (logs.length === 0) return [];
      const best = logs.reduce((a, b) =>
        b.weight > a.weight || (b.weight === a.weight && b.reps > a.reps) ? b : a,
      );
      return [{ sessionId: session.id, date: session.date, weight: best.weight, reps: best.reps }];
    })
    .sort((a, b) => a.date.localeCompare(b.date));
}

/** Máquinas en las que la sesión supera el peso máximo anterior. La primera vez no cuenta. */
export function findRecords(session: WorkoutSession, sessions: WorkoutSession[]): string[] {
  const previous = sessions.filter(({ id, date }) => id !== session.id && date <= session.date);
  const maxWeight = (list: WorkoutSession[], machineId: string) =>
    Math.max(0, ...list.flatMap((s) => completedLogs(s, machineId)).map((log) => log.weight));
  return [...new Set(session.items.map((item) => item.machineId))].filter((machineId) => {
    if (ASSISTED_MACHINES.has(machineId)) return false;
    const before = maxWeight(previous, machineId);
    return before > 0 && maxWeight([session], machineId) > before;
  });
}

/** La rutina con los pesos y descansos usados en la sesión, o null si no cambia nada. */
export function routineWithResults(routine: Routine, session: WorkoutSession): Routine | null {
  let changed = false;
  const items = routine.items.map((item) => {
    const done = session.items.find(
      ({ routineItemId, machineId }) => routineItemId === item.id && machineId === item.machineId,
    );
    const last = done?.logs.filter((log) => log.completed).at(-1);
    if (!done || !last) return item;
    if (last.weight === item.targetWeight && done.restSeconds === item.restSeconds) return item;
    changed = true;
    return { ...item, targetWeight: last.weight, restSeconds: done.restSeconds };
  });
  return changed ? { ...routine, items } : null;
}
