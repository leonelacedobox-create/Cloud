import { describe, expect, it } from 'vitest';
import { haversine, offset } from '@/core/gps/geo';
import { compactable, compactRoute, compactRuns, COMPACT_TOL_M } from './compact';
import type { TrackPoint } from './engine';
import { decodeRoute, encodeRoute, parseRecord, type RunRecord } from './record';

const BA = { lat: -34.6, lon: -58.4 };

/** Ruta serpenteante: avanza al norte con un vaivén lateral de ±6 m (lo que 3 m guarda y 10 m alisa). */
function wiggly(meters: number, pauseAt?: number): TrackPoint[] {
  const pts: TrackPoint[] = [];
  let d = 0;
  for (let m = 0; m <= meters; m += 5) {
    const p = offset(BA, m, 6 * Math.sin((m / 60) * 2 * Math.PI));
    const prev = pts[pts.length - 1];
    if (prev) d += haversine(prev, p);
    pts.push({ lat: p.lat, lon: p.lon, t: m * 300, e: m * 300, d, s: pauseAt !== undefined && m > pauseAt ? 1 : 0 });
  }
  return pts;
}

const run = (id: string, date: string, route: string[]): RunRecord => ({
  id, date, startedAt: 0, endedAt: 1, durationMs: 1, distanceM: 3000, kcal: 200, avgPaceS: 300, maxSpeedMs: 4, splitsMs: [300000, 300000, 300000],
  best1kMs: 290000, best5kMs: null, route, source: 'gps', kg: 90, goal: null, targetPaceS: null, intervals: null,
});

describe('compactar rutas viejas', () => {
  it('la ruta compactada ocupa menos, conserva tramos y extremos, y apenas cambia la distancia', () => {
    const route = encodeRoute(wiggly(3000, 1500));
    const small = compactRoute(route);
    expect(small).toHaveLength(2);
    expect(small.join('').length).toBeLessThan(route.join('').length * 0.6);
    const a = decodeRoute(route);
    const b = decodeRoute(small);
    expect(b[0]!.lat).toBeCloseTo(a[0]!.lat, 5);
    expect(b.at(-1)!.lat).toBeCloseTo(a.at(-1)!.lat, 5);
    expect(b.at(-1)!.d).toBeGreaterThan(2900); // alisar el vaivén acorta, pero no inventa ni pierde el recorrido
  });

  it('solo toca carreras de más de 180 días, con ruta y sin compactar; no cambia estadísticas', () => {
    const route = encodeRoute(wiggly(2000));
    const runs = [run('old', '2026-01-10', route), run('new', '2026-12-01', route), run('manual', '2025-01-01', [])];
    expect(compactable(runs, '2026-12-17').map((r) => r.id)).toEqual(['old']);
    const r = compactRuns(runs, '2026-12-17');
    expect(r.touched).toBe(1);
    expect(r.savedChars).toBeGreaterThan(0);
    const old = r.runs[0]!;
    expect(old.routeTolM).toBe(COMPACT_TOL_M);
    expect({ ...old, route: route, routeTolM: undefined }).toEqual({ ...runs[0], routeTolM: undefined });
    expect(r.runs[1]).toBe(runs[1]);
    // idempotente: la segunda pasada no hace nada
    const again = compactRuns(r.runs, '2026-12-17');
    expect(again.touched).toBe(0);
    expect(again.runs[0]).toBe(r.runs[0]);
  });

  it('la marca sobrevive al guardar y leer', () => {
    const r = compactRuns([run('old', '2025-01-01', encodeRoute(wiggly(1000)))], '2026-12-17').runs[0]!;
    expect(parseRecord(JSON.parse(JSON.stringify(r)))?.routeTolM).toBe(COMPACT_TOL_M);
  });
});
