import { describe, expect, it } from 'vitest';
import { evaluateDay, type DayFacts } from '@/core/discipline/verdict';
import { cueFor } from './cues';
import { ROUTINES, circuit, PREP_S } from './routines';
import { buildTimeline, countdownBeat, doneUntil, positionAt } from './timeline';
import { parseWorkout, workoutDay, type Workout } from './workout';

describe('línea de tiempo de rutina', () => {
  const tl = buildTimeline(circuit(['jacks', 'burpees'], 40, 20));
  it('arma prep + trabajo/pausa sin pausa al final', () => {
    expect(tl.steps.map((s) => s.kind)).toEqual(['prep', 'work', 'rest', 'work']);
    expect(tl.totalMs).toBe((PREP_S + 40 + 20 + 40) * 1000);
  });
  it('ubica el paso por tiempo absoluto', () => {
    expect(positionAt(tl, 0).step?.kind).toBe('prep');
    const p = positionAt(tl, (PREP_S + 5) * 1000);
    expect(p.step?.move).toBe('jacks');
    expect(p.leftMs).toBe(35_000);
    expect(p.next?.move).toBe('burpees');
    expect(positionAt(tl, tl.totalMs).finished).toBe(true);
  });
  it('cuenta trabajo y kcal hasta donde llegó', () => {
    const half = doneUntil(tl, (PREP_S + 20) * 1000, 90);
    expect(half.workS).toBe(20);
    expect(half.kcal).toBeCloseTo((8 * 90 * 20) / 3600, 1);
    const all = doneUntil(tl, tl.totalMs + 99_000, 90);
    expect(all.totalS).toBe(PREP_S + 100);
    expect(all.workS).toBe(80);
    // tijeras 8 MET, burpees 10, pausa 2
    expect(all.kcal).toBeCloseTo((8 * 90 * 40 + 10 * 90 * 40 + 2 * 90 * 20) / 3600, 1);
  });
  it('pita en 3, 2 y 1', () => {
    expect(countdownBeat(3200, 2900)).toBe(3);
    expect(countdownBeat(2900, 2700)).toBeNull();
    expect(countdownBeat(1100, 900)).toBe(1);
  });
});

describe('rutinas express', () => {
  it('duran 10 y 15 minutos', () => {
    expect(Math.round(buildTimeline(ROUTINES.express10.steps).totalMs / 60_000)).toBe(10);
    expect(Math.round(buildTimeline(ROUTINES.express15.steps).totalMs / 60_000)).toBe(15);
  });
});

describe('voz de la rutina', () => {
  const tl = buildTimeline(circuit(['squats', 'pushups'], 30, 15));
  it('anuncia el primer ejercicio en la preparación, cada paso y el final', () => {
    expect(cueFor(null, positionAt(tl, 0)).speak).toBe('Preparate. Primero: Sentadillas.');
    const go = cueFor(positionAt(tl, 9_900), positionAt(tl, 10_100));
    expect(go).toEqual({ beep: 'go', speak: 'Sentadillas. 30 segundos.' });
    expect(cueFor(positionAt(tl, 39_900), positionAt(tl, 40_100)).speak).toBe('Pausa. Sigue: Flexiones.');
    expect(cueFor(positionAt(tl, 36_900), positionAt(tl, 37_100))).toEqual({ beep: 'tick' });
    expect(cueFor(positionAt(tl, tl.totalMs - 100), positionAt(tl, tl.totalMs)).speak).toBe('Rutina terminada.');
  });
});

describe('registro de sesiones', () => {
  const w = (o: Partial<Workout>): Workout => ({ id: 'x', date: '2026-12-17', ts: 1, kind: 'express', label: 'Quema 10', totalS: 600, workS: 400, kcal: 90, ...o });
  it('valida lo leído', () => {
    expect(parseWorkout(w({}))).toEqual(w({}));
    expect(parseWorkout(w({ workS: 700 }))).toBeNull();
    expect(parseWorkout({ ...w({}), kind: 'yoga' })).toBeNull();
  });
  it('calentar y enfriar suman kcal pero no cuentan como entrenamiento', () => {
    const d = workoutDay([w({}), w({ id: 'y', kind: 'warmup', totalS: 240, kcal: 15 })], '2026-12-17');
    expect(d.trainMin).toBe(10);
    expect(d.allMin).toBe(14);
    expect(d.kcal).toBe(105);
  });
  it('10 min de rutina salvan el día sin carrera', () => {
    const f: DayFacts = { day: '2026-12-17', eaten: 1500, foodEntries: 3, limit: 1800, burned: 90, kmRun: 0, minutesTrained: 0, strengthSessions: 0, stepsChecked: false, bodyKg: 90 };
    expect(evaluateDay(f).reasons).toContain('noTrain');
    expect(evaluateDay({ ...f, workoutMin: 9.9 }).trained).toBe(false);
    expect(evaluateDay({ ...f, workoutMin: 10 }).status).toBe('ok');
  });
});

describe('Quema 10 alcanza justo el mínimo', () => {
  it('completa son 10 min: cuenta como día entrenado', () => {
    expect(buildTimeline(ROUTINES.express10.steps).totalMs).toBe(600_000);
  });
});
