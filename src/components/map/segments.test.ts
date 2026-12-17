import { describe, expect, it } from 'vitest';
import { colorByPace, segmentsOf } from './segments';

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

describe('colorByPace', () => {
  it('verde si el ritmo es mejor que el objetivo, rojo si no', () => {
    const pt = (i: number, e: number, d: number, s = 0) => ({ lat: i, lon: 0, s, e, d });
    // objetivo 300 s/km = 300 ms/m. Tramo 1 a 250 ms/m (rápido), tramo 2 a 400 ms/m (lento)
    const pts = [pt(0, 0, 0), pt(1, 2500, 10), pt(2, 5000, 20), pt(3, 9000, 30), pt(4, 13000, 40), pt(5, 17000, 50)];
    const lines = colorByPace(pts, 300, 1);
    expect(lines.map((l) => l.fast)).toEqual([true, false]);
    expect(lines[0]!.coords).toHaveLength(3);
  });
});
