import { describe, expect, it } from 'vitest';
import type { TrackPoint } from './engine';
import { smoothPace, smoothSpeed, SMOOTH_TAU_MS } from './smoothPace';

/** Ruta sintética: velocidades (m/s) por lectura, una lectura cada `dt` ms. */
function track(speeds: number[], dt = 1000, seg = () => 0): TrackPoint[] {
  const pts: TrackPoint[] = [{ lat: 0, lon: 0, t: 0, e: 0, d: 0, s: seg() }];
  speeds.forEach((v, k) => {
    const p = pts[pts.length - 1]!;
    pts.push({ lat: 0, lon: 0, t: p.t + dt, e: p.e + dt, d: p.d + (v * dt) / 1000, s: seg() });
    void k;
  });
  return pts;
}

describe('smoothPace', () => {
  it('ritmo constante: exacto', () => {
    expect(smoothPace(track(Array(60).fill(3.333333)))).toBeCloseTo(300, 0);
  });
  it('una lectura loca apenas lo mueve (ventana fija saltaba mucho más)', () => {
    const speeds = Array(60).fill(3.333333);
    speeds[59] = 8; // salto de GPS
    const p = smoothPace(track(speeds))!;
    expect(p).toBeGreaterThan(240); // no baja a 2:05/km
    expect(p).toBeLessThan(300);
  });
  it('un cambio real aparece en pocos TAU', () => {
    const p = smoothPace(track([...Array(60).fill(2.5), ...Array(36).fill(4)]))!; // 6:40 → 4:10
    expect(p).toBeLessThan(260);
  });
  it('lecturas espaciadas no se subestiman', () => {
    expect(smoothPace(track(Array(12).fill(3.333333), 10_000))).toBeCloseTo(300, 0);
  });
  it('no cruza pausas: sólo el tramo actual', () => {
    let k = 0;
    const pts = track([...Array(40).fill(5), ...Array(30).fill(2.5)], 1000, () => (k++ < 41 ? 0 : 1));
    expect(smoothPace(pts)).toBeCloseTo(400, 0);
  });
  it('sin datos o parado: null', () => {
    expect(smoothPace([])).toBeNull();
    expect(smoothPace(track([3]))).toBeNull(); // 3 m: menos del mínimo
    expect(smoothPace(track(Array(60).fill(0.3)))).toBeNull();
    expect(smoothSpeed(track(Array(60).fill(3)), SMOOTH_TAU_MS)).toBeCloseTo(3, 5);
  });
});
