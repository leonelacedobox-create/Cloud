import { beforeEach, describe, expect, it } from 'vitest';
import { circuit } from '@/core/training/routines';
import { cancelRoutine, elapsedOf, finishRoutine, parseSession, routineStore, skipStep, startRoutine, togglePause } from './routine';
import { workoutsStore } from './workouts';

const T0 = Date.parse('2026-12-17T10:00:00');
const steps = circuit(['jacks', 'burpees'], 40, 20); // 10 + 40 + 20 + 40 = 110 s

describe('rutina guiada', () => {
  beforeEach(() => {
    cancelRoutine();
    workoutsStore.set([]);
  });
  it('la pausa congela el reloj', () => {
    startRoutine({ kind: 'express', label: 'T', steps, kg: 90 }, T0);
    togglePause(T0 + 30_000);
    expect(elapsedOf(routineStore.get()!, T0 + 90_000)).toBe(30_000);
    togglePause(T0 + 90_000);
    expect(elapsedOf(routineStore.get()!, T0 + 100_000)).toBe(40_000);
  });
  it('completa: guarda todo; cortada: guarda lo hecho y la marca', () => {
    startRoutine({ kind: 'express', label: 'T', steps, kg: 90 }, T0);
    const w = finishRoutine(T0 + 200_000);
    expect(w).toMatchObject({ totalS: 110, workS: 80, kind: 'express' });
    expect(w?.partial).toBeUndefined();
    startRoutine({ kind: 'express', label: 'T', steps, kg: 90 }, T0);
    const p = finishRoutine(T0 + 70_000);
    expect(p).toMatchObject({ totalS: 70, workS: 40, partial: true });
    expect(workoutsStore.get()).toHaveLength(2);
  });
  it('menos de un minuto no se guarda', () => {
    startRoutine({ kind: 'express', label: 'T', steps, kg: 90 }, T0);
    expect(finishRoutine(T0 + 45_000)).toBeNull();
    expect(workoutsStore.get()).toHaveLength(0);
    expect(routineStore.get()).toBeNull();
  });
  it('saltar un ejercicio no lo cuenta como hecho', () => {
    startRoutine({ kind: 'express', label: 'T', steps, kg: 90 }, T0);
    skipStep(T0 + 15_000); // 5 s de tijeras y salta
    const w = finishRoutine(T0 + 200_000);
    expect(w?.workS).toBe(45);
    expect(w?.totalS).toBe(75);
    expect(w?.partial).toBe(true);
  });
  it('descarta al abrir una rutina abandonada hace más de 3 h', () => {
    const s = { kind: 'express', label: 'T', steps, kg: 90, startedAt: T0, pausedAt: null, pausedMs: 0 };
    expect(parseSession(s, T0 + 60_000)).not.toBeNull();
    expect(parseSession(s, T0 + 4 * 3600_000)).toBeNull();
  });
});
