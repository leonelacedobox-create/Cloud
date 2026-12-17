import { describe, expect, it } from 'vitest';
import { expectedWaterMl, hydration } from './hydration';

const at = (h: number, m = 0) => new Date(2026, 11, 17, h, m);

describe('hydration', () => {
  it('esperado lineal 07→21 h, en vasos de 250', () => {
    expect(expectedWaterMl(3000, at(6))).toBe(0);
    expect(expectedWaterMl(3000, at(14))).toBe(1500);
    expect(expectedWaterMl(3000, at(15))).toBe(1500); // 1714 → 1500
    expect(expectedWaterMl(3000, at(23))).toBe(3000);
  });
  it('estados', () => {
    expect(hydration(3000, 3000, at(10)).status).toBe('done');
    expect(hydration(500, 3000, at(14))).toMatchObject({ status: 'behind', deficit: 1000, remaining: 2500 });
    expect(hydration(1250, 3000, at(14))).toMatchObject({ status: 'ok', deficit: 250 });
  });
});
