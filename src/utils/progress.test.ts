import { describe, expect, it } from 'vitest';
import { ROUTINE_TEMPLATES } from '../data/routines';
import { INITIAL_MACHINES } from '../data/machines';
import type { Routine, WorkoutSession } from '../types/gym';
import { findRecords, lastLogs, machineProgress, routineWithResults } from './progress';
import { completeSet, startWorkout } from './workout';

const routine = (machineId: string, targetWeight: number): Routine => ({
  id: 'r', name: 'R',
  items: [{ id: 'i', machineId, targetSets: 1, targetReps: 10, targetWeight, restSeconds: 60 }],
});
const done = (machineId: string, weight: number, day: number): WorkoutSession =>
  completeSet(startWorkout(routine(machineId, weight), day * 86_400_000), 0).active.session;

describe('progreso', () => {
  const [old, mid, recent] = [done('a', 20, 1), done('a', 25, 2), done('a', 30, 3)];
  const sessions = [recent, mid, old];

  it('encuentra la última vez y ordena la evolución por fecha', () => {
    expect(lastLogs(sessions, 'a')[0]?.weight).toBe(30);
    expect(lastLogs(sessions, 'b')).toEqual([]);
    expect(machineProgress(sessions, 'a').map((p) => p.weight)).toEqual([20, 25, 30]);
  });

  it('solo cuenta récord si supera un peso anterior', () => {
    expect(findRecords(recent, sessions)).toEqual(['a']);
    expect(findRecords(old, sessions)).toEqual([]);
    expect(findRecords(done('a', 30, 4), sessions)).toEqual([]);
    const assisted = [done('fondos-asistidos', 30, 1)];
    expect(findRecords(done('fondos-asistidos', 40, 2), assisted)).toEqual([]);
  });

  it('lleva a la rutina el peso usado, o nada si no cambió', () => {
    expect(routineWithResults(routine('a', 20), recent)?.items[0]?.targetWeight).toBe(30);
    expect(routineWithResults(routine('a', 30), recent)).toBeNull();
  });
});

it('las rutinas de partida solo usan máquinas del catálogo', () => {
  const ids = new Set(INITIAL_MACHINES.map(({ id }) => id));
  expect(ROUTINE_TEMPLATES.flatMap((t) => t.machineIds).filter((id) => !ids.has(id))).toEqual([]);
});
