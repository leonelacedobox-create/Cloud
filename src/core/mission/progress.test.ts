import { describe, expect, it } from 'vitest';
import { clampPct, progressPct } from './progress';

describe('progressPct', () => {
  it('porcentaje exacto', () => {
    expect(progressPct(100, 94, 88)).toBeCloseTo(50);
    expect(progressPct(100, 100, 88)).toBe(0);
    expect(progressPct(100, 88, 88)).toBeCloseTo(100);
  });
  it('retroceso negativo y superación >100', () => {
    expect(progressPct(100, 101.2, 88)).toBeCloseTo(-10);
    expect(progressPct(100, 86.8, 88)).toBeCloseTo(110);
    expect(clampPct(-10)).toBe(0);
    expect(clampPct(110)).toBe(100);
  });
});
