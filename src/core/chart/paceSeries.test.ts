import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { paceSeries, paceTicks, ROLL_N, runPace } from './paceSeries';

let n = 0;
const run = (date: string, paceS: number | null, km = 5): RunRecord => ({
  id: 'r' + n++,
  date,
  startedAt: Date.parse(date + 'T08:00:00Z') + n,
  endedAt: 0,
  durationMs: 0,
  distanceM: km * 1000,
  kcal: 0,
  avgPaceS: paceS,
  maxSpeedMs: 0,
  splitsMs: [],
  best1kMs: null,
  best5kMs: null,
  route: [],
  source: 'manual',
  kg: 90,
  goal: null,
  targetPaceS: null,
  intervals: null,
});

describe('serie de ritmo', () => {
  it('descarta cortas, nulas y absurdas', () => {
    expect(runPace(run('2026-01-01', 330, 0.8))).toBeNull();
    expect(runPace(run('2026-01-01', null))).toBeNull();
    expect(runPace(run('2026-01-01', 90))).toBeNull();
    expect(runPace(run('2026-01-01', 330))).toBe(330);
  });
  it('ventana de 90 días y media móvil que no se reinicia en el borde', () => {
    const runs = [run('2026-01-01', 400), run('2026-01-02', 390), run('2026-01-03', 380), run('2026-01-04', 370), run('2026-01-05', 360), run('2026-04-20', 350)];
    const s = paceSeries(runs, '90d', '2026-04-30');
    expect(s.from).toBe('2026-01-31');
    expect(s.points.map((p) => p.paceS)).toEqual([350]);
    // media de 390..350 aunque las primeras 4 queden fuera de la ventana
    expect(s.rolling).toEqual([{ i: s.points[0]!.i, paceS: (390 + 380 + 370 + 360 + 350) / 5 }]);
  });
  it('tendencia: últimas 5 vs 5 anteriores (negativo = más rápido)', () => {
    const runs = Array.from({ length: ROLL_N * 2 }, (_, k) => run(`2026-03-${String(k + 1).padStart(2, '0')}`, k < ROLL_N ? 360 : 340));
    const s = paceSeries(runs, 'all', '2026-03-20');
    expect(s.trend).toEqual({ recentS: 340, prevS: 360, deltaS: -20 });
    expect(s.best?.paceS).toBe(340);
    expect(s.from).toBe('2026-03-01');
  });
  it('dominio en múltiplos de 15 s con margen', () => {
    const s = paceSeries([run('2026-03-01', 301), run('2026-03-02', 359)], 'all', '2026-03-05');
    expect(s.yMin % 15).toBe(0);
    expect(s.yMax % 15).toBe(0);
    expect(s.yMin).toBeLessThan(301);
    expect(s.yMax).toBeGreaterThan(359);
    expect(s.trend).toBeNull();
  });
  it('sin carreras: serie vacía y dominio por defecto', () => {
    const s = paceSeries([], 'all', '2026-03-05');
    expect(s.points).toEqual([]);
    expect(s.best).toBeNull();
    expect(s.yMax).toBeGreaterThan(s.yMin);
  });
  it('marcas de ritmo', () => {
    expect(paceTicks(300, 360)).toEqual([300, 315, 330, 345, 360]);
    expect(paceTicks(240, 480)).toEqual([240, 300, 360, 420, 480]);
    expect(paceTicks(-1, 1e9).length).toBeLessThanOrEqual(13); // ritmo dañado en un respaldo
  });
});
