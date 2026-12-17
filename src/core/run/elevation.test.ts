import { describe, expect, it } from 'vitest';
import type { TrackPoint } from './engine';
import { elevation } from './elevation';

const pts = (alts: (number | null)[], seg = (_i: number) => 0): TrackPoint[] =>
  alts.map((a, i) => ({ lat: 0, lon: 0, t: i * 1000, e: i * 1000, d: i * 3, s: seg(i), ...(a === null ? {} : { a }) }));

describe('elevation', () => {
  it('una subida limpia de 30 m y bajada de 20 m', () => {
    const up = Array.from({ length: 31 }, (_, i) => 100 + i);
    const down = Array.from({ length: 20 }, (_, i) => 129 - i);
    const e = elevation(pts([...up, ...down]))!;
    expect(e.gainM).toBeGreaterThanOrEqual(28);
    expect(e.gainM).toBeLessThanOrEqual(30);
    expect(e.lossM).toBeGreaterThanOrEqual(16);
    expect(e.maxM).toBeGreaterThanOrEqual(128); // la mediana recorta el pico
  });
  it('ruido de ±3 m en llano: 0 m (antes de la histéresis sumaba decenas)', () => {
    const flat = Array.from({ length: 200 }, (_, i) => 50 + ((i * 7) % 7) - 3);
    expect(elevation(pts(flat))!.gainM).toBe(0);
  });
  it('un pico suelto de 25 m no cuenta', () => {
    const flat: number[] = Array(40).fill(50);
    flat[20] = 75;
    expect(elevation(pts(flat))!.gainM).toBe(0);
  });
  it('sin altitud suficiente: null', () => {
    expect(elevation(pts(Array(30).fill(null)))).toBeNull();
    expect(elevation(pts([...Array(9).fill(50)]))).toBeNull();
    expect(elevation(pts([...Array(10).fill(50), ...Array(30).fill(null)]))).toBeNull();
  });
  it('no suma lo que pasó en una pausa', () => {
    const a = [...Array(20).fill(50), ...Array(20).fill(90)];
    expect(elevation(pts(a, (i) => (i < 20 ? 0 : 1)))!.gainM).toBe(0);
  });
});
