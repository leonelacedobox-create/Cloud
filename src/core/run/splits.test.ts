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

import { partialSplit, splitStreak } from './splits';

describe('racha y parcial', () => {
  const sp = (km: number, dur: number) => ({ km, atMs: 0, durationMs: dur });
  it('racha de km cada vez más rápidos', () => {
    expect(splitStreak([sp(1, 340), sp(2, 330), sp(3, 320), sp(4, 335), sp(5, 300)])).toBe(2);
    expect(splitStreak([sp(1, 300)])).toBe(0);
  });
  it('tramo parcial final', () => {
    const pts = [{ e: 0, d: 0 }, { e: 400_000, d: 1300 }];
    expect(partialSplit(pts, [{ km: 1, atMs: 300_000, durationMs: 300_000 }], 400_000)).toEqual({ distM: 300, durationMs: 100_000 });
    expect(partialSplit([{ e: 0, d: 1020 }], [{ km: 1, atMs: 1, durationMs: 1 }], 5)).toBeNull();
  });
});
