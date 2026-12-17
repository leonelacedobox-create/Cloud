import { describe, expect, it } from 'vitest';
import { checkRoute, gapMsOf } from './routeCheck';

const base = { distanceM: 5000, activeMs: 1_500_000, maxSpeedMs: 4.5, gapMs: 0, quality: 95, intervals: false };

describe('filtro de rutas', () => {
  it('una carrera normal pasa limpia', () => {
    expect(checkRoute(base)).toEqual([]);
  });
  it('corta, vehículo, huecos y calidad', () => {
    expect(checkRoute({ ...base, distanceM: 120 })).toEqual(['short']);
    expect(checkRoute({ ...base, distanceM: 120, intervals: true })).toEqual([]);
    expect(checkRoute({ ...base, maxSpeedMs: 12 })).toEqual(['vehicle']);
    expect(checkRoute({ ...base, distanceM: 12_000, activeMs: 1_200_000 })).toEqual(['vehicle']); // 36 km/h de promedio
    expect(checkRoute({ ...base, gapMs: 500_000 })).toEqual(['gaps']);
    expect(checkRoute({ ...base, gapMs: 90_000 })).toEqual([]); // 6 % del tiempo
    expect(checkRoute({ ...base, quality: 40 })).toEqual(['quality']);
  });
  it('huecos dentro del tramo, no entre pausas', () => {
    const pts = [
      { e: 0, s: 0 },
      { e: 1000, s: 0 },
      { e: 31_000, s: 0 },
      { e: 90_000, s: 1 },
      { e: 95_000, s: 1 },
    ];
    expect(gapMsOf(pts)).toBe(30_000);
  });
});
