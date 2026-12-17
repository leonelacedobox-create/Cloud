import { describe, expect, it } from 'vitest';
import { msToMidnight } from './useToday';

describe('medianoche', () => {
  it('cuenta hasta las 00:00:00.050 locales del día siguiente', () => {
    expect(msToMidnight(new Date(2026, 11, 17, 23, 59, 30))).toBe(30_050);
    expect(msToMidnight(new Date(2026, 11, 17, 0, 0, 0))).toBe(24 * 3600_000 + 50);
    expect(msToMidnight(new Date(2026, 11, 31, 23, 0, 0))).toBe(3600_000 + 50); // cambio de año
  });
});
