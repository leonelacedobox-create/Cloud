import { describe, expect, it } from 'vitest';
import { addFix, initialRun, startRun } from './engine';
import { straightRun } from './sim';
import { computeSplits } from './splits';

describe('splits', () => {
  it('interpola el cruce exacto de cada km', () => {
    const pts = [
      { lat: 0, lon: 0, t: 0, e: 0, d: 0, s: 0 },
      { lat: 0, lon: 0, t: 0, e: 300_000, d: 900, s: 0 },
      { lat: 0, lon: 0, t: 0, e: 400_000, d: 1100, s: 0 },
      { lat: 0, lon: 0, t: 0, e: 700_000, d: 2100, s: 0 },
    ];
    const s = computeSplits(pts);
    expect(s).toHaveLength(2);
    expect(s[0]!.atMs).toBeCloseTo(350_000);
    expect(s[1]!.atMs).toBeCloseTo(670_000);
    expect(s[1]!.durationMs).toBeCloseTo(320_000);
  });
  it('carrera simulada a ritmo constante', () => {
    let r = startRun(initialRun(), 0);
    for (const f of straightRun({ lat: -34.6, lon: -58.4 }, 0, 3, 1100, 2)) r = addFix(r, f);
    const s = computeSplits(r.points);
    expect(s).toHaveLength(3);
    for (const sp of s) expect(sp.durationMs / 1000).toBeCloseTo(333.3, -1);
  });
});
