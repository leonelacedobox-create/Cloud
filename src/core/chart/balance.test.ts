import { describe, expect, it } from 'vitest';
import { balanceSeries, dayRange, KCAL_PER_KG, type EnergyDay } from './balance';

const day = (d: string, eaten: number | null, over = 0): EnergyDay => ({
  day: d,
  logged: eaten !== null,
  eaten: eaten ?? 0,
  limit: 1800,
  burned: 200,
  tdee: 2500 + over,
});

describe('balance calórico', () => {
  const days = dayRange('2026-03-01', '2026-03-15').map((d, i) => day(d, i === 3 ? null : i === 5 ? 2600 : 1500));
  it('exceso respecto del límite: negativo bajo, positivo excedido, null sin registro', () => {
    const b = balanceSeries(days, '2026-03-15', null);
    expect(b.bars[0]!.excess).toBe(1500 - 2000);
    expect(b.bars[3]!.excess).toBeNull();
    expect(b.bars[5]!.excess).toBe(600);
    expect(b.overDays).toBe(1);
    expect(b.unloggedDays).toBe(1);
    expect(b.loggedDays).toBe(13); // hoy no cuenta
  });
  it('kg teóricos por lo anotado (sin hoy ni días sin registro)', () => {
    const b = balanceSeries(days, '2026-03-15', null);
    const deficit = 12 * (2700 - 1500) + (2700 - 2600);
    expect(b.theoKg).toBeCloseTo(-deficit / KCAL_PER_KG);
    expect(b.verdict).toBeNull();
  });
  it('veredicto: real pierde menos que el teórico → subregistro', () => {
    const theo = balanceSeries(days, '2026-03-15', null).theoKg;
    expect(balanceSeries(days, '2026-03-15', theo + 1.5).verdict).toBe('underreport');
    expect(balanceSeries(days, '2026-03-15', theo - 1.5).verdict).toBe('ahead');
    expect(balanceSeries(days, '2026-03-15', theo + 0.3).verdict).toBe('consistent');
  });
  it('dominio simétrico mínimo y en pasos redondos', () => {
    const b = balanceSeries(days, '2026-03-15', null);
    expect(b.yMin).toBeLessThanOrEqual(-500);
    expect(b.yMax).toBeGreaterThanOrEqual(600);
    expect(Math.abs(b.yMin % 250)).toBe(0);
  });
});
