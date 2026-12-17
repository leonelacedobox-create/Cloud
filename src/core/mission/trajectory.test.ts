import { describe, expect, it } from 'vitest';
import { deviationKg, idealWeightAt } from './trajectory';

const p = { startWeight: 100, targetWeight: 90, startDate: '2026-01-01T00:00:00', deadline: '2026-01-10' };

describe('trayectoria ideal', () => {
  it('interpola linealmente y se recorta en los extremos', () => {
    expect(idealWeightAt(p, new Date('2025-12-01T00:00:00'))).toBe(100);
    expect(idealWeightAt(p, new Date('2026-02-01T00:00:00'))).toBe(90);
    const mid = new Date((new Date('2026-01-01T00:00:00').getTime() + new Date('2026-01-10T23:59:59.999').getTime()) / 2);
    expect(idealWeightAt(p, mid)).toBeCloseTo(95, 5);
  });
  it('desvío positivo = atrasado', () => {
    expect(deviationKg(p, 101, new Date('2025-12-01T00:00:00'))).toBeCloseTo(1);
    expect(deviationKg(p, 89.5, new Date('2026-02-01T00:00:00'))).toBeCloseTo(-0.5);
  });
});
