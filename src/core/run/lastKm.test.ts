import { describe, expect, it } from 'vitest';
import type { TrackPoint } from './engine';
import { lastKmTrend, rollingPace } from './lastKm';

const track = (speeds: number[]): TrackPoint[] => {
  const out: TrackPoint[] = [{ lat: 0, lon: 0, t: 0, e: 0, d: 0, s: 0 }];
  for (const v of speeds) {
    const p = out[out.length - 1]!;
    out.push({ lat: 0, lon: 0, t: p.t + 1000, e: p.e + 1000, d: p.d + v, s: 0 });
  }
  return out;
};

describe('ritmo del último km', () => {
  it('ventana móvil de 1000 m', () => {
    // 600 s a 2.5 m/s (1500 m, 6:40) y 250 s a 4 m/s (1000 m, 4:10)
    expect(rollingPace(track([...Array(600).fill(2.5), ...Array(250).fill(4)]))).toBeCloseTo(250, 0);
  });
  it('interpola dentro de un tramo', () => {
    // a 3.333 m/s: 1000 m = 300 s exactos aunque el corte caiga entre lecturas
    expect(rollingPace(track(Array(400).fill(10 / 3)))).toBeCloseTo(300, 0);
  });
  it('antes del primer km: null', () => {
    expect(rollingPace(track(Array(100).fill(3)))).toBeNull();
    expect(rollingPace([])).toBeNull();
  });
  it('tendencia contra el promedio', () => {
    expect(lastKmTrend(330, 315)).toBe('slower');
    expect(lastKmTrend(300, 315)).toBe('faster');
    expect(lastKmTrend(320, 315)).toBe('even');
    expect(lastKmTrend(null, 315)).toBeNull();
  });
});
