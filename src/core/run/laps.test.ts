import { describe, expect, it } from 'vitest';
import { addLap, bestLap, isLaps, lapRows } from './laps';

describe('vueltas manuales', () => {
  it('ignora el doble toque', () => {
    let l = addLap([], 60_000, 250);
    l = addLap(l, 61_000, 254);
    expect(l).toHaveLength(1);
    l = addLap(l, 120_000, 500);
    expect(l).toEqual([
      { e: 60_000, d: 250 },
      { e: 120_000, d: 500 },
    ]);
  });
  it('filas con la vuelta abierta al final', () => {
    const rows = lapRows(
      [
        { e: 100_000, d: 400 },
        { e: 190_000, d: 800 },
      ],
      { e: 220_000, d: 900 },
    );
    expect(rows.map((r) => [r.n, r.ms, r.m, Math.round(r.paceS!), r.open])).toEqual([
      [1, 100_000, 400, 250, false],
      [2, 90_000, 400, 225, false],
      [3, 30_000, 100, 300, true],
    ]);
    expect(bestLap(rows)).toBe(2);
  });
  it('sin vueltas no inventa una', () => {
    expect(lapRows([], { e: 100_000, d: 400 })).toEqual([]);
  });
  it('vuelta sin distancia: sin ritmo', () => {
    expect(lapRows([{ e: 60_000, d: 5 }])[0]!.paceS).toBeNull();
  });
  it('validación', () => {
    expect(isLaps([{ e: 1, d: 2 }])).toBe(true);
    expect(isLaps([{ e: -1, d: 2 }])).toBe(false);
    expect(isLaps('x')).toBe(false);
  });
});
