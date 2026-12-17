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

describe('historial de predicción', async () => {
  const { predictionHistory, predictionDrift } = await import('./predict');
  it('una predicción por día con los datos de ese día; la fecha se adelanta si acelera', () => {
    // 10 días a −0.05/día, últimos 6 a −0.2/día
    const kgs = [...Array.from({ length: 10 }, (_, i) => 92 - i * 0.05), ...Array.from({ length: 6 }, (_, i) => 91.5 - (i + 1) * 0.2)];
    const h = predictionHistory(series(kgs), 85, addDays(T, 60), T, 14);
    expect(h).toHaveLength(14);
    expect(h.at(-1)!.day).toBe(T);
    const d = predictionDrift(h)!;
    expect(d.days).toBeLessThan(0);
  });
  it('sin fecha → null, sin deriva', () => {
    const h = predictionHistory([], 85, T, T, 5);
    expect(h.every((p) => p.vsDeadline === null && p.kind === 'insufficient')).toBe(true);
    expect(predictionDrift(h)).toBeNull();
  });
});

describe('estado tarde con histéresis', async () => {
  const { lateState } = await import('./predict');
  const eta = (vs: number) => ({ kind: 'eta' as const, date: T, days: 10, early: T, late: T, rateKgWeek: -0.5, smoothKg: 90, vsDeadline: vs, beyond: false });
  it('umbrales y memoria', () => {
    expect(lateState(eta(5), false)).toBe(true);
    expect(lateState(eta(2), true)).toBe(true);
    expect(lateState(eta(2), false)).toBe(false);
    expect(lateState(eta(0), true)).toBe(false);
    expect(lateState({ kind: 'stalled', rateKgWeek: 0, smoothKg: 90 }, false)).toBe(true);
    expect(lateState({ kind: 'insufficient', points: 0, span: 0 }, null)).toBeNull();
    expect(lateState({ kind: 'done', lastKg: 84 }, true)).toBe(false);
  });
});

describe('tono y línea para compartir', async () => {
  const { predictionTone, predictionBadge } = await import('./predict');
  const eta = (vs: number, beyond = false) => ({ kind: 'eta' as const, date: '2027-01-28', days: 10, early: T, late: T, rateKgWeek: -0.5, smoothKg: 90, vsDeadline: vs, beyond });
  it('verde en fecha, ámbar hasta 2 días, rojo después', () => {
    expect(predictionTone(eta(-4))).toBe('ok');
    expect(predictionTone(eta(0))).toBe('ok');
    expect(predictionTone(eta(2))).toBe('active');
    expect(predictionTone(eta(3))).toBe('alert');
    expect(predictionTone(eta(-10, true))).toBe('alert');
  });
  it('texto corto; nada si falta data o ya llegó', () => {
    expect(predictionBadge(eta(-4))).toEqual({ text: 'LLEGADA 28/01/2027', tone: 'ok' });
    expect(predictionBadge(eta(9, true))!.text).toBe('LLEGADA: +3 AÑOS');
    expect(predictionBadge({ kind: 'stalled', rateKgWeek: 0, smoothKg: 90 })).toEqual({ text: 'LLEGADA: NUNCA', tone: 'alert' });
    expect(predictionBadge({ kind: 'insufficient', points: 1, span: 0 })).toBeNull();
    expect(predictionBadge({ kind: 'done', lastKg: 84 })).toBeNull();
  });
});
