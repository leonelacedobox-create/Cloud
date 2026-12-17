import { describe, expect, it } from 'vitest';
import { linear, nearestIndex, niceStep, pathOf, stepTicks, ticks } from './scale';
import { deviationOn, idealOn, weightSeries } from './weightSeries';

const P = { startWeight: 100, targetWeight: 90, startDate: new Date(2026, 0, 1, 8).toISOString(), deadline: '2026-03-01' };
const W = [
  { date: '2026-01-01', kg: 100 },
  { date: '2026-01-15', kg: 98.2 },
  { date: '2026-02-01', kg: 96.9 },
];

describe('scale', () => {
  it('linear y su inversa', () => {
    const s = linear(0, 10, 100, 200);
    expect(s(5)).toBe(150);
    expect(s.invert(150)).toBe(5);
    const inv = linear(80, 100, 150, 0); // eje Y invertido
    expect(inv(100)).toBe(0);
    expect(inv(80)).toBe(150);
  });
  it('marcas redondas', () => {
    expect(niceStep(10, 4)).toBe(2.5);
    expect(niceStep(10, 2)).toBe(5);
    expect(ticks(89.2, 100.8, 4)).toEqual([90, 95, 100]);
    expect(ticks(95.1, 96.9, 4)).toEqual([95.5, 96, 96.5]);
    expect(ticks(0, 420, 3)).toEqual([0, 100, 200, 300, 400]); // datos normales: igual que antes
  });
  it('un dato imposible no traba el eje: pocas marcas, nunca un bucle sin fin', () => {
    const t0 = Date.now();
    expect(ticks(0, 1e9, 4)).toEqual([0, 1e8, 2e8, 3e8, 4e8, 5e8, 6e8, 7e8, 8e8, 9e8, 1e9]);
    expect(ticks(-5, 1e308, 4).length).toBeLessThanOrEqual(13); // sumar el paso a 1e308 no lo mueve
    expect(ticks(0, Infinity)).toEqual([]);
    expect(ticks(Number.NaN, 5)).toEqual([]);
    expect(stepTicks(0, 3_000_000, 1000)).toHaveLength(4);
    expect(Date.now() - t0).toBeLessThan(100);
  });
  it('vecino más cercano', () => {
    expect(nearestIndex([], 3)).toBe(-1);
    expect(nearestIndex([0, 10, 20], 4)).toBe(0);
    expect(nearestIndex([0, 10, 20], 6)).toBe(1);
    expect(nearestIndex([0, 10, 20], 99)).toBe(2);
  });
  it('path', () => {
    expect(pathOf([{ x: 0, y: 1 }, { x: 2.25, y: 3 }])).toBe('M0.0,1.0L2.3,3.0');
  });
});

describe('weightSeries', () => {
  it('misión: inicio → límite, meta incluida, hoy marcado', () => {
    const s = weightSeries(P, W, 'mission', '2026-02-01');
    expect(s.from).toBe('2026-01-01');
    expect(s.to).toBe('2026-03-01');
    expect(s.span).toBe(59);
    expect(s.real.map((r) => r.i)).toEqual([0, 14, 31]);
    expect(s.todayI).toBe(31);
    expect(s.showTarget).toBe(true);
    expect(s.yMin).toBeLessThan(90);
    expect(s.yMax).toBeGreaterThan(100);
    expect(s.ideal).toHaveLength(2);
    expect(s.ideal[1]!.kg).toBe(90);
  });
  it('reciente: 30 días hasta hoy, meta fuera de rango se oculta', () => {
    const s = weightSeries(P, W, 'recent', '2026-02-10');
    expect(s.from).toBe('2026-01-12');
    expect(s.to).toBe('2026-02-10');
    expect(s.real.map((r) => r.day)).toEqual(['2026-01-15', '2026-02-01']);
    expect(s.todayI).toBeNull();
    expect(s.showTarget).toBe(false);
  });
  it('reciente no arranca antes de la misión', () => {
    const s = weightSeries(P, W.slice(0, 1), 'recent', '2026-01-05');
    expect(s.from).toBe('2026-01-01');
    expect(s.yMax - s.yMin).toBeGreaterThanOrEqual(2);
  });
  it('misión vencida se extiende hasta hoy con quiebre en el límite', () => {
    const s = weightSeries(P, W, 'mission', '2026-03-20');
    expect(s.to).toBe('2026-03-20');
    expect(s.ideal.map((r) => r.day)).toEqual(['2026-01-01', '2026-03-01', '2026-03-20']);
    expect(s.ideal[2]!.kg).toBe(90);
  });
  it('ideal y desvío por día', () => {
    expect(idealOn(P, '2026-01-01')).toBeCloseTo(100, 0);
    const mid = idealOn(P, '2026-01-30');
    expect(mid).toBeGreaterThan(94.5);
    expect(mid).toBeLessThan(95.5);
    expect(deviationOn(P, { day: '2026-01-30', kg: mid + 0.5 })).toBeCloseTo(0.5, 6);
  });
});

describe('proyección sobre el gráfico de peso', async () => {
  const { forecastOf } = await import('./weightSeries');
  const s = { from: '2026-03-01', to: '2026-04-30', span: 60, real: [], ideal: [], target: 85, showTarget: true, todayI: 20, yMin: 84, yMax: 95 };
  it('llega dentro de la ventana → termina en la meta el día de llegada', () => {
    const f = forecastOf(s, '2026-03-21', 90, -0.1, '2026-05-10');
    const g = forecastOf(s, '2026-03-21', 90, -0.1, '2026-04-20')!;
    expect(g.arrives).toBe(true);
    expect(g.points[1]).toEqual({ day: '2026-04-20', i: 50, kg: 85 });
    expect(f!.arrives).toBe(false);
    expect(f!.points[1].i).toBe(60);
    expect(f!.points[1].kg).toBeCloseTo(90 - 0.1 * 40);
  });
  it('sin hoy en la ventana o sin bajar → nada', () => {
    expect(forecastOf({ ...s, todayI: null }, '2026-03-21', 90, -0.1, '2026-04-20')).toBeNull();
    expect(forecastOf(s, '2026-03-21', 90, 0, '2026-04-20')).toBeNull();
  });
});
