import { describe, expect, it } from 'vitest';
import { whtr, whtrBand, whtrProgress } from './whtr';

describe('cintura/altura', () => {
  it('bandas', () => {
    expect([0.39, 0.45, 0.5, 0.59, 0.6].map(whtrBand)).toEqual(['low', 'healthy', 'risk', 'risk', 'high']);
  });
  it('ratio y cm a la meta', () => {
    expect(whtr(99, 180)).toEqual({ ratio: 0.55, band: 'risk', targetCm: 90, toTargetCm: 9 });
    expect(whtr(85, 180)!.toTargetCm).toBe(0);
  });
  it('sin datos o datos imposibles: null', () => {
    expect(whtr(null, 180)).toBeNull();
    expect(whtr(90, null)).toBeNull();
    expect(whtr(90, 50)).toBeNull();
  });
  it('progreso entre primera y última', () => {
    expect(whtrProgress(108, 99, 180)).toBe(-0.05);
    expect(whtrProgress(null, 99, 180)).toBeNull();
  });
});
