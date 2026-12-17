import { describe, expect, it } from 'vitest';
import { fitRoute, fitSeries } from './project';

describe('proyección', () => {
  it('ruta centrada y dentro de la caja, sin deformar', () => {
    const pts = [
      { lat: -34.6, lon: -58.4 },
      { lat: -34.59, lon: -58.4 },
      { lat: -34.59, lon: -58.39 },
    ];
    const box = { x: 0, y: 0, w: 200, h: 100 };
    const r = fitRoute(pts, box, 10);
    for (const p of r) {
      expect(p.x).toBeGreaterThanOrEqual(10 - 1e-6);
      expect(p.x).toBeLessThanOrEqual(190 + 1e-6);
      expect(p.y).toBeGreaterThanOrEqual(10 - 1e-6);
      expect(p.y).toBeLessThanOrEqual(90 + 1e-6);
    }
    // norte arriba: el punto más al norte tiene menor y
    expect(r[1]!.y).toBeLessThan(r[0]!.y);
    // proporción: 0.01° lat ≈ 0.01°·cos(lat) lon → dx/dy ≈ cos(34.6°)
    const dy = r[0]!.y - r[1]!.y;
    const dx = r[2]!.x - r[1]!.x;
    expect(dx / dy).toBeCloseTo(Math.cos((34.5967 * Math.PI) / 180), 2);
    expect(fitRoute([], box)).toEqual([]);
  });
  it('un solo punto no explota', () => {
    const r = fitRoute([{ lat: 1, lon: 1 }], { x: 0, y: 0, w: 100, h: 100 });
    expect(Number.isFinite(r[0]!.x)).toBe(true);
  });
  it('serie', () => {
    const r = fitSeries([{ x: 0, y: 100 }, { x: 10, y: 90 }], { x: 0, y: 0, w: 100, h: 50 }, 90, 100, 0, 10);
    expect(r).toEqual([{ x: 0, y: 0 }, { x: 100, y: 50 }]);
  });
});
