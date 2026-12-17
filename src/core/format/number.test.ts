import { describe, expect, it } from 'vitest';
import { parseDecimal, signed } from './number';

describe('parseDecimal', () => {
  it('acepta coma o punto', () => {
    expect(parseDecimal('92,4')).toBe(92.4);
    expect(parseDecimal(' 80.25 ')).toBe(80.25);
    expect(parseDecimal('85')).toBe(85);
  });
  it('rechaza basura', () => {
    expect(parseDecimal('')).toBeNull();
    expect(parseDecimal('9a')).toBeNull();
    expect(parseDecimal('-3')).toBeNull();
    expect(parseDecimal('1,2,3')).toBeNull();
  });
  it('signed', () => {
    expect(signed(0.44)).toBe('+0.4');
    expect(signed(-1.25, 2)).toBe('−1.25');
    expect(signed(0)).toBe('±0.0');
  });
});
