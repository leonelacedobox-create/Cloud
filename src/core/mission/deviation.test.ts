import { describe, expect, it } from 'vitest';
import { computePlan } from './deficit';
import { deviationReport, lossRate } from './deviation';

const plan = computePlan(95, 85, '2027-01-30', '2026-12-01'); // 10 kg en 61 días

describe('deviationReport', () => {
  it('atrasado: gramos, kcal y km', () => {
    const r = deviationReport(0.354, 95, plan, []);
    expect(r.grams).toBe(350);
    expect(r.status).toBe('behind');
    expect(r.kcal).toBeCloseTo(2725.8, 1);
    expect(r.km).toBeCloseTo(2725.8 / (95 * 1.036), 3);
    expect(r.requiredGPerDay).toBeCloseTo(10000 / 61, 3);
    expect(r.actualGPerDay).toBeNull();
  });
  it('adelantado y en curva', () => {
    expect(deviationReport(-0.42, 95, plan, []).status).toBe('ahead');
    expect(deviationReport(-0.42, 95, plan, []).grams).toBe(-420);
    expect(deviationReport(0.08, 95, plan, []).status).toBe('on');
  });
  it('sin días restantes y kilos pendientes → requerido infinito', () => {
    const p = { ...plan, daysLeft: 0 };
    expect(deviationReport(1, 95, p, []).requiredGPerDay).toBe(Infinity);
  });
});

describe('lossRate', () => {
  it('ventana de ~7 días hacia atrás', () => {
    const w = [
      { date: '2026-12-01', kg: 96 },
      { date: '2026-12-03', kg: 95.6 },
      { date: '2026-12-08', kg: 95 },
      { date: '2026-12-10', kg: 94.8 },
    ];
    // base: 03/12 (≤ 10−7 = 03/12) → 0.8 kg en 7 días
    expect(lossRate(w)).toBeCloseTo(800 / 7, 6);
  });
  it('null con pocos datos o pocos días', () => {
    expect(lossRate([])).toBeNull();
    expect(lossRate([{ date: '2026-12-01', kg: 90 }])).toBeNull();
    expect(lossRate([{ date: '2026-12-01', kg: 90 }, { date: '2026-12-02', kg: 89 }])).toBeNull();
  });
  it('subida = ritmo negativo', () => {
    expect(lossRate([{ date: '2026-12-01', kg: 90 }, { date: '2026-12-05', kg: 90.4 }])).toBeCloseTo(-100, 6);
  });
});
