import { describe, expect, it } from 'vitest';
import { haversine, offset } from './geo';

describe('geo', () => {
  const ba = { lat: -34.6037, lon: -58.3816 };
  it('haversine ≈ distancia real', () => {
    expect(haversine(ba, offset(ba, 1000, 0))).toBeCloseTo(1000, 0);
    expect(haversine(ba, offset(ba, 0, 500))).toBeCloseTo(500, 0);
    expect(haversine(ba, ba)).toBe(0);
  });
});
