import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { predictArrival, requiredKgWeek } from './predict';

const T = '2026-03-20';
const series = (kgs: number[], step = 1) => kgs.map((kg, i) => ({ date: addDays(T, -(kgs.length - 1 - i) * step), kg }));

describe('predicción de llegada', () => {
  it('ritmo lineal exacto → fecha exacta, sin rango', () => {
    // −0.1 kg/día, hoy 90.0, meta 85 → 50 días
    const p = predictArrival(series([90.6, 90.5, 90.4, 90.3, 90.2, 90.1, 90.0]), 85, addDays(T, 60), T);
    expect(p.kind).toBe('eta');
    if (p.kind !== 'eta') return;
    expect(p.days).toBe(50);
    expect(p.date).toBe(addDays(T, 50));
    expect(p.rateKgWeek).toBeCloseTo(-0.7);
    expect(p.smoothKg).toBeCloseTo(90);
    expect(p.vsDeadline).toBe(-10);
    expect(p.early).toBe(p.date);
    expect(p.late).toBe(p.date);
  });
  it('ruido → rango optimista/pesimista alrededor de la fecha', () => {
    const p = predictArrival(series([91.0, 90.4, 90.7, 90.1, 90.4, 89.8, 90.0]), 85, addDays(T, 60), T);
    expect(p.kind).toBe('eta');
    if (p.kind !== 'eta') return;
    expect(p.early <= p.date).toBe(true);
    expect(p.late === null || p.late >= p.date).toBe(true);
  });
  it('pocos pesajes o poco rango de días → insuficiente', () => {
    expect(predictArrival(series([90, 89.9]), 85, T, T).kind).toBe('insufficient');
    expect(predictArrival([{ date: T, kg: 90 }, { date: T, kg: 90 }, { date: addDays(T, -1), kg: 90.1 }], 85, T, T)).toEqual({ kind: 'insufficient', points: 3, span: 1 });
  });
  it('ignora pesajes fuera de la ventana de 7 días', () => {
    const old = [{ date: addDays(T, -30), kg: 100 }, ...series([90.3, 90.2, 90.1, 90.0])];
    const p = predictArrival(old, 85, addDays(T, 90), T);
    expect(p.kind).toBe('eta');
    if (p.kind === 'eta') expect(p.rateKgWeek).toBeCloseTo(-0.7);
  });
  it('sin bajar → estancado; subiendo → estancado', () => {
    expect(predictArrival(series([90, 90, 90, 90]), 85, T, T).kind).toBe('stalled');
    expect(predictArrival(series([89.5, 89.8, 90, 90.2]), 85, T, T).kind).toBe('stalled');
  });
  it('ya en la meta', () => {
    expect(predictArrival(series([85.4, 85.1, 84.9]), 85, T, T)).toEqual({ kind: 'done', lastKg: 84.9 });
  });
  it('ritmo ínfimo → más de 3 años', () => {
    const p = predictArrival(series([90.06, 90.05, 90.04, 90.03, 90.02, 90.01, 90.0]), 70, T, T);
    expect(p.kind).toBe('eta');
    if (p.kind === 'eta') expect(p.beyond).toBe(true);
  });
  it('ritmo necesario', () => {
    expect(requiredKgWeek(90, 85, addDays(T, 35), T)).toBeCloseTo(1);
    expect(requiredKgWeek(84, 85, T, T)).toBe(0);
    expect(requiredKgWeek(90, 85, T, T)).toBe(Infinity);
  });
});
