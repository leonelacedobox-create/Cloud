import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { extraKcalDay, gapToDeadline, KCAL_KG, kcalPerKm, scenarioBase, scenarioEta } from './scenario';

const T = '2026-03-20';

describe('simulador de escenarios', () => {
  const base = { kg: 90, slope: -0.05, assumed: false }; // 350 g/sem
  it('sin extra = ritmo medido; con 385 kcal/día extra baja el doble', () => {
    const r0 = scenarioEta(base, 85, addDays(T, 60), T, 0);
    expect(r0).toMatchObject({ kind: 'eta', days: 100, vsDeadline: 40 });
    const r1 = scenarioEta(base, 85, addDays(T, 60), T, 0.05 * KCAL_KG);
    expect(r1).toMatchObject({ kind: 'eta', days: 50, vsDeadline: -10 });
  });
  it('subiendo de peso y poco extra → nunca', () => {
    expect(scenarioEta({ kg: 90, slope: 0.02, assumed: false }, 85, T, T, 100).kind).toBe('never');
  });
  it('km por semana a kcal/día con el peso actual', () => {
    expect(extraKcalDay(0, 7, 90)).toBeCloseTo(kcalPerKm(90));
    expect(extraKcalDay(200, 0, 90)).toBe(200);
  });
  it('brecha al límite en kcal/día y km/semana', () => {
    // necesita 5 kg en 50 días = −0.1/día; mide −0.05 → faltan 0.05 kg/día = 385 kcal
    const g = gapToDeadline(base, 85, addDays(T, 50), T)!;
    expect(g.kcalDay).toBeCloseTo(385);
    expect(g.kmWeek).toBeCloseTo((385 * 7) / kcalPerKm(90));
    expect(gapToDeadline({ ...base, slope: -0.2 }, 85, addDays(T, 50), T)).toBeNull();
    expect(gapToDeadline(base, 85, T, T)).toBeNull();
  });
  it('base: sin ritmo medido arranca de 0 y lo marca', () => {
    expect(scenarioBase({ kind: 'insufficient', points: 1, span: 0 }, 92)).toEqual({ kg: 92, slope: 0, assumed: true });
  });
});
