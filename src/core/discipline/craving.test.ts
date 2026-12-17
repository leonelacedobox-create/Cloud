import { describe, expect, it } from 'vitest';
import { cravingCost, cravingStats, parseCravings, warningAt, WARNINGS } from './craving';

describe('antojo', () => {
  it('costo en km y minutos', () => {
    const c = cravingCost(500, 90);
    expect(c.km).toBeCloseTo(500 / 93.24, 6);
    expect(c.minutes).toBeCloseTo(c.km * 6, 6);
  });
  it('frases rotan cada 30 s', () => {
    expect(warningAt(0)).toBe(WARNINGS[0]);
    expect(warningAt(29_999)).toBe(WARNINGS[0]);
    expect(warningAt(30_000)).toBe(WARNINGS[1]);
    expect(warningAt(0, WARNINGS.length + 2)).toBe(WARNINGS[2]);
  });
  it('estadísticas y racha', () => {
    const s = cravingStats([
      { ts: 1, outcome: 'resisted' },
      { ts: 2, outcome: 'gave' },
      { ts: 3, outcome: 'resisted' },
      { ts: 4, outcome: 'resisted' },
    ]);
    expect(s).toEqual({ resisted: 3, gave: 1, streak: 2, rate: 0.75 });
    expect(cravingStats([]).rate).toBeNull();
  });
  it('parse', () => {
    expect(parseCravings(null)).toBeNull();
    expect(parseCravings({ active: 5, log: [{ ts: 1, outcome: 'resisted' }, { ts: 2, outcome: 'x' }] })).toEqual({ active: 5, log: [{ ts: 1, outcome: 'resisted' }] });
  });
});
