import { describe, expect, it } from 'vitest';
import { kcalFromTrack } from './calories';
import type { TrackPoint } from './engine';
import { groupMinutes, kcalPerMinute, kcalStats } from './kcalMinutes';

const track = (speeds: number[], dt = 1000): TrackPoint[] => {
  const out: TrackPoint[] = [{ lat: 0, lon: 0, t: 0, e: 0, d: 0, s: 0 }];
  for (const v of speeds) {
    const p = out[out.length - 1]!;
    out.push({ lat: 0, lon: 0, t: p.t + dt, e: p.e + dt, d: p.d + (v * dt) / 1000, s: 0 });
  }
  return out;
};

describe('kcal minuto a minuto', () => {
  it('la suma coincide con el total', () => {
    const pts = track([...Array(200).fill(3), ...Array(100).fill(1.5), ...Array(30).fill(4)]);
    const per = kcalPerMinute(pts, 80);
    expect(per).toHaveLength(6);
    expect(per.reduce((s, v) => s + v, 0)).toBeCloseTo(kcalFromTrack(pts, 80), 6);
  });
  it('reparte un tramo que cruza el minuto', () => {
    const per = kcalPerMinute(track([3, 3], 40_000), 80); // tramos de 40 s: 0–40, 40–80
    expect(per[0]! / per[1]!).toBeCloseTo(60 / 20, 6);
  });
  it('caminar quema menos por minuto', () => {
    const per = kcalPerMinute(track([...Array(60).fill(3), ...Array(60).fill(1.5)]), 80);
    expect(per[0]!).toBeGreaterThan(per[1]! * 2);
  });
  it('agrupa carreras largas', () => {
    const g = groupMinutes(Array(130).fill(10));
    expect(g.size).toBe(3);
    expect(g.bars).toHaveLength(44);
    expect(g.bars[0]).toEqual({ from: 0, mins: 3, kcal: 30 });
    expect(g.bars.at(-1)).toEqual({ from: 129, mins: 1, kcal: 10 });
  });
  it('estadísticas sin el minuto parcial', () => {
    const s = kcalStats([10, 14, 12, 3], 190_000)!;
    expect(s.avg).toBe(12);
    expect(s.peakMin).toBe(1);
    expect(s.peakKcal).toBe(14);
    expect(s.total).toBe(39);
    expect(kcalStats([], 0)).toBeNull();
  });
});
