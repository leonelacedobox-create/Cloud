import { describe, expect, it } from 'vitest';
import { fmtDelta, ghostDeltaS, ghostGapM } from './ghost';

describe('liebre virtual', () => {
  it('adelante / atrás', () => {
    // objetivo 5:00/km; a los 5:00 llevo 1050 m → adelante 15 s
    expect(ghostDeltaS(1050, 300_000, 300)).toBeCloseTo(-15);
    expect(ghostDeltaS(950, 300_000, 300)).toBeCloseTo(15);
    expect(ghostGapM(1050, 300_000, 300)).toBeCloseTo(50);
  });
  it('formato', () => {
    expect(fmtDelta(-15.2)).toBe('−15 S');
    expect(fmtDelta(20)).toBe('+20 S');
  });
});
