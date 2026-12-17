import { describe, expect, it } from 'vitest';
import { easeOutCubic, tweenAt, tweenMs } from './tween';

describe('tween', () => {
  it('easing acotado y monótono', () => {
    expect(easeOutCubic(-1)).toBe(0);
    expect(easeOutCubic(0)).toBe(0);
    expect(easeOutCubic(1)).toBe(1);
    expect(easeOutCubic(2)).toBe(1);
    expect(easeOutCubic(0.5)).toBeCloseTo(0.875);
    let prev = 0;
    for (let k = 0; k <= 1; k += 0.05) {
      expect(easeOutCubic(k)).toBeGreaterThanOrEqual(prev);
      prev = easeOutCubic(k);
    }
  });
  it('interpola en ambos sentidos', () => {
    expect(tweenAt(100, 200, 0)).toBe(100);
    expect(tweenAt(100, 200, 1)).toBe(200);
    expect(tweenAt(200, 100, 0.5)).toBeCloseTo(112.5);
  });
  it('duración acotada y creciente con el salto', () => {
    expect(tweenMs(0, 1)).toBeGreaterThanOrEqual(250);
    expect(tweenMs(0, 1e6)).toBe(700);
    expect(tweenMs(0, 10)).toBeLessThan(tweenMs(0, 1000));
    expect(tweenMs(0, 0.5, 0.1)).toBe(tweenMs(0, 5));
  });
});
