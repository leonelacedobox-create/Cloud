import { describe, expect, it } from 'vitest';
import { dec, hm, int, num, parseDecimal, pct, signed } from './number';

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
    expect(signed(0.44)).toBe('+0,4');
    expect(signed(-1.25, 2)).toBe('−1,25');
    expect(signed(0)).toBe('±0,0');
  });
  it('dec: coma decimal, punto de miles, sin «menos cero»', () => {
    expect(dec(6.012, 2)).toBe('6,01');
    expect(dec(89.45)).toBe('89,5');
    expect(dec(1234.56)).toBe('1.234,6');
    expect(dec(1234567, 0)).toBe('1.234.567');
    expect(dec(999.96)).toBe('1.000,0');
    expect(dec(-1234.5, 2)).toBe('−1.234,50');
    expect(dec(-0.01)).toBe('0,0');
    expect(dec(-0.04, 0)).toBe('0');
    expect(dec(0.5, 0)).toBe('1');
    expect(dec(NaN)).toBe('—');
    expect(dec(Infinity, 2)).toBe('—');
  });
  it('int: entero redondeado con punto de miles', () => {
    expect(int(2695.4)).toBe('2.695');
    expect(int(999.5)).toBe('1.000');
    expect(int(-1500)).toBe('−1.500');
    expect(int(42)).toBe('42');
  });
  it('hm: horas → H:MM sin «:60»', () => {
    expect(hm(7.5)).toBe('7:30');
    expect(hm(7.999)).toBe('8:00');
    expect(hm(0)).toBe('0:00');
    expect(hm(6.25)).toBe('6:15');
  });
  it('num y pct', () => {
    expect(num(21.5)).toBe('21,5');
    expect(num(20)).toBe('20');
    expect(num(20.04)).toBe('20');
    expect(num(1500.25, 2)).toBe('1.500,25');
    expect(num(7.1, 2)).toBe('7,1');
    expect(pct(58.4)).toBe('58\u00a0%');
  });
});
