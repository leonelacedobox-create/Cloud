import { describe, expect, it } from 'vitest';
import type { ActiveWorkout, Routine } from '../types/gym';
import * as w from './workout';

const NOW = 1_000_000;
const item = (machineId: string, targetSets: number, restSeconds = 60) => ({
  id: machineId, machineId, targetSets, targetReps: 10, targetWeight: 20, restSeconds,
});
const start = (...items: Routine['items']) => w.startWorkout({ id: 'r', name: 'R', items }, NOW);
const step = (active: ActiveWorkout) => w.completeSet({ ...active, rest: null }, NOW);

describe('entrenamiento', () => {
  it('recorre series, cambia de máquina y termina', () => {
    let result = step(start(item('a', 2), item('b', 1)));
    expect(result.outcome).toBe('next-set');
    expect(result.active.rest).toEqual({ endsAt: NOW + 60_000, totalSeconds: 60, changesMachine: false });
    expect(w.currentStep(result.active)?.log.setNumber).toBe(2);

    result = step(result.active);
    expect(result.outcome).toBe('next-machine');
    expect(result.active.itemIndex).toBe(1);
    expect(result.active.rest?.changesMachine).toBe(true);

    result = step(result.active);
    expect(result.outcome).toBe('finished');
    expect(w.sessionStats(result.active.session)).toEqual({ completed: 3, total: 3 });
  });

  it('ignora un doble toque durante el descanso', () => {
    const { active } = step(start(item('a', 3)));
    expect(w.completeSet(active, NOW).active).toBe(active);
  });

  it('no descansa si el descanso es 0', () => {
    expect(step(start(item('a', 2, 0))).active.rest).toBeNull();
  });

  it('retoma al final el ejercicio pospuesto', () => {
    const active = start(item('a', 1), item('b', 1));
    const postponed = { ...active, itemIndex: w.nextPendingIndex(active)! };
    const result = step(postponed);
    expect(result.outcome).toBe('next-machine');
    expect(result.active.itemIndex).toBe(0);
  });

  it('ajusta solo las series pendientes', () => {
    const { active } = step(start(item('a', 3)));
    const logs = w.adjustSet(active, { weight: 25 }).session.items[0]!.logs;
    expect(logs.map((log) => log.weight)).toEqual([20, 25, 25]);
  });

  it('usa el descanso ajustado solo en el ejercicio actual', () => {
    const active = w.adjustRest(start(item('a', 2), item('b', 1)), 120);
    expect(active.session.items.map((i) => i.restSeconds)).toEqual([120, 60]);
    expect(step(active).active.rest?.totalSeconds).toBe(120);
  });

  it('suma y resta descanso sin bajar de cero', () => {
    const { active } = step(start(item('a', 2)));
    expect(w.extendRest(active, 15, NOW).rest).toMatchObject({ endsAt: NOW + 75_000, totalSeconds: 75 });
    expect(w.extendRest(active, -90, NOW).rest?.endsAt).toBe(NOW);
  });

  it('deshace la última serie, también al cambiar de máquina', () => {
    const first = start(item('a', 1), item('b', 1));
    const undone = w.undoSet(step(first).active);
    expect(undone.itemIndex).toBe(0);
    expect(undone.rest).toBeNull();
    expect(undone.session).toEqual(first.session);
    expect(w.undoSet(undone)).toBe(undone);
  });

  it('el cronómetro de cardio anota los minutos hechos y se puede deshacer', () => {
    const running = w.startCardio(start(item('cinta', 2)), NOW);
    expect(running.cardio).toEqual({ endsAt: NOW + 600_000, totalSeconds: 600 });
    const { active } = w.completeSet(running, NOW + 240_000);
    expect(active.cardio).toBeNull();
    expect(active.session.items[0]!.logs.map((log) => log.reps)).toEqual([4, 10]);
    expect(w.undoSet(active).session.items[0]!.logs[0]!.reps).toBe(10);
  });
});
