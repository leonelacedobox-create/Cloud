import { describe, expect, it } from 'vitest';
import type { TrackPoint } from './engine';
import type { RunRecord } from './record';
import { pickReference, timeAt, vsLast } from './vsLast';

const ref: TrackPoint[] = Array.from({ length: 301 }, (_, i) => ({ lat: 0, lon: 0, t: 0, e: i * 1000, d: i * 10 / 3, s: 0 })); // 5:00/km, 1 km

describe('comparación contra la carrera anterior', () => {
  it('tiempo en una distancia', () => {
    expect(timeAt(ref, 500)).toBeCloseTo(150_000, 0);
    expect(timeAt(ref, 0)).toBe(0);
    expect(timeAt(ref, 1001)).toBeNull();
  });
  it('adelante o atrás en segundos', () => {
    expect(vsLast(ref, 500, 140_000)).toEqual({ kind: 'race', deltaS: -10 });
    expect(vsLast(ref, 500, 165_000)).toEqual({ kind: 'race', deltaS: 15 });
    expect(vsLast(ref, 50, 10_000)).toBeNull();
  });
  it('pasada la distancia anterior', () => {
    const v = vsLast(ref, 1200, 360_000)!;
    expect(v.kind).toBe('beyond');
    if (v.kind === 'beyond') {
      expect(Math.round(v.extraM)).toBe(200);
      expect(v.refMs).toBe(300_000);
    }
  });
  it('elige la última carrera GPS útil', () => {
    const r = (id: string, startedAt: number, extra: Partial<RunRecord> = {}) => ({ id, startedAt, source: 'gps', intervals: null, route: ['x'], distanceM: 3000, ...extra }) as RunRecord;
    const runs = [r('a', 1), r('b', 3, { source: 'manual' }), r('c', 4, { distanceM: 300 }), r('d', 2), r('e', 5, { intervals: { warmS: 1 } as never })];
    expect(pickReference(runs)?.id).toBe('d');
    expect(pickReference(runs, 'd')?.id).toBe('a');
    expect(pickReference([])).toBeNull();
  });
});
