import { describe, expect, it } from 'vitest';
import { niceMax } from './scale';

describe('tope del eje', () => {
  it('redondea hacia arriba, nunca corta el dato', () => {
    expect(niceMax(235, 3)).toBe(300);
    expect(niceMax(19.1 * 1.05, 3)).toBe(30);
    expect(niceMax(20, 4)).toBe(20);
    expect(niceMax(0)).toBe(1);
  });
});
