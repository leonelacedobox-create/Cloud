import { describe, expect, it } from 'vitest';
import { composeLimit, debtAdjust } from './autoAdjust';

describe('ajuste automático', () => {
  it('sin exceso neto no recorta', () => {
    expect(debtAdjust([])).toBe(0);
    expect(debtAdjust([300, -500, 100])).toBe(0);
  });
  it('devuelve el exceso neto en 7 días, con tope', () => {
    expect(debtAdjust([700, 0, 0])).toBe(100);
    expect(debtAdjust([5000, 2000])).toBe(300);
  });
  it('compone base, deuda, escudo y piso', () => {
    expect(composeLimit(2000, 100, 0, 1500)).toMatchObject({ limit: 1900, shield: 0, floored: false });
    expect(composeLimit(2000, 100, 0.1, 1500)).toMatchObject({ shield: 190, limit: 1710 });
    expect(composeLimit(1600, 200, 0.1, 1500)).toMatchObject({ limit: 1500, floored: true });
    expect(composeLimit(1400, 0, 0, 1500)).toMatchObject({ limit: 1500, floored: false });
  });
});
