import { describe, expect, it } from 'vitest';
import type { TrackPoint } from './engine';
import { movingMs, timeBreakdown } from './moving';

const pts = (speeds: number[], seg = (_i: number) => 0): TrackPoint[] => {
  const out: TrackPoint[] = [{ lat: 0, lon: 0, t: 0, e: 0, d: 0, s: seg(0) }];
  speeds.forEach((v, i) => {
    const p = out[out.length - 1]!;
    out.push({ lat: 0, lon: 0, t: p.t + 1000, e: p.e + 1000, d: p.d + v, s: seg(i + 1) });
  });
  return out;
};

describe('tiempo en movimiento', () => {
  it('descuenta el tiempo parado sin pausar', () => {
    expect(movingMs(pts([...Array(60).fill(3), ...Array(30).fill(0.1), ...Array(10).fill(3)]))).toBe(70_000);
  });
  it('no cuenta el salto entre tramos', () => {
    expect(movingMs(pts([3, 3, 3, 3], (i) => (i < 3 ? 0 : 1)))).toBe(3000); // 4 tramos de 1 s, uno cruza la pausa
  });
  it('desglose', () => {
    const b = timeBreakdown(1_200_000, 1_000_000, 900_000);
    expect(b).toEqual({ totalMs: 1_200_000, activeMs: 1_000_000, movingMs: 900_000, stoppedMs: 300_000, movingPct: 75 });
    expect(timeBreakdown(0, 0, 0).movingPct).toBe(0);
    expect(timeBreakdown(500, 1000, 2000).movingMs).toBe(1000); // nunca más que el activo
  });
});
