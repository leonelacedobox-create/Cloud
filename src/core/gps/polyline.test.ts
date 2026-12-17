import { describe, expect, it } from 'vitest';
import { offset } from './geo';
import { decode, encode, simplify } from './polyline';

describe('polyline', () => {
  it('ida y vuelta con 3 dimensiones', () => {
    const rows = [
      [-34.60372, -58.38159, 0],
      [-34.60401, -58.38099, 12],
      [-34.60511, -58.37999, 47],
    ];
    const enc = encode(rows, [1e5, 1e5, 1]);
    expect(decode(enc, [1e5, 1e5, 1])).toEqual(rows);
  });
  it('ejemplo canónico de Google', () => {
    expect(encode([[38.5, -120.2], [40.7, -120.95], [43.252, -126.453]], [1e5, 1e5])).toBe('_p~iF~ps|U_ulLnnqC_mqNvxq`@');
  });
  it('simplifica una recta a sus extremos y conserva esquinas', () => {
    const A = { lat: -34.6, lon: -58.4 };
    const line = Array.from({ length: 50 }, (_, i) => offset(A, i * 5, 0));
    expect(simplify(line, 2)).toHaveLength(2);
    const corner = [...line, ...Array.from({ length: 50 }, (_, i) => offset(line[49]!, 0, (i + 1) * 5))];
    expect(simplify(corner, 2)).toHaveLength(3);
  });
  it('detecta datos truncados', () => {
    expect(() => decode('_p~iF~ps|', [1e5, 1e5, 1])).toThrow();
  });
});
