import { describe, expect, it } from 'vitest';
import { segmentsOf } from './segments';

describe('segmentsOf', () => {
  it('corta la ruta en cada pausa', () => {
    const pts = [
      { lat: 0, lon: 0, s: 0 },
      { lat: 1, lon: 1, s: 0 },
      { lat: 5, lon: 5, s: 1 },
      { lat: 6, lon: 6, s: 1 },
    ];
    expect(segmentsOf(pts)).toEqual([
      [[0, 0], [1, 1]],
      [[5, 5], [6, 6]],
    ]);
    expect(segmentsOf([])).toEqual([]);
  });
});
