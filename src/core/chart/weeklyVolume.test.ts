import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { weeklyVolume } from './weeklyVolume';

const run = (date: string, km: number): RunRecord => ({
  id: date + km,
  date,
  startedAt: 0,
  endedAt: 0,
  durationMs: 0,
  distanceM: km * 1000,
  kcal: km * 100,
  avgPaceS: 330,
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

describe('volumen semanal', () => {
  // 2026-03-02 es lunes
  const runs = [run('2026-03-02', 5), run('2026-03-04', 7), run('2026-03-10', 20), run('2026-03-17', 3)];
  it('agrupa lunes–domingo, marca la semana en curso', () => {
    const v = weeklyVolume(runs, '2026-03-18', '2026-03-01', 12);
    expect(v.weeks.map((w) => [w.ws, w.km, w.runs, w.current])).toEqual([
      ['2026-02-23', 0, 0, false],
      ['2026-03-02', 12, 2, false],
      ['2026-03-09', 20, 1, false],
      ['2026-03-16', 3, 1, true],
    ]);
  });
  it('meta = desafío de km (prom. 4 semanas previas × 1.15, mín. 10)', () => {
    const v = weeklyVolume(runs, '2026-03-18', '2026-03-01', 12);
    expect(v.weeks[1]!.target).toBe(10);
    expect(v.weeks[1]!.met).toBe(true);
    // previas a 16/03: 20 + 12 + 0 + 0 = 32 / 4 = 8 → 9.2 → mín 10
    expect(v.weeks[3]!.target).toBe(10);
    expect(v.weeks[3]!.met).toBe(false);
  });
  it('promedio sólo de semanas completas y techo redondo', () => {
    const v = weeklyVolume(runs, '2026-03-18', '2026-03-01', 12);
    expect(v.avgKm).toBeCloseTo((0 + 12 + 20) / 3);
    expect(v.yMax % 5).toBe(0);
    expect(v.yMax).toBeGreaterThanOrEqual(23);
  });
  it('tope de n semanas', () => {
    const v = weeklyVolume([], '2026-06-01', '2025-01-01', 12);
    expect(v.weeks).toHaveLength(12);
    expect(v.weeks.at(-1)!.current).toBe(true);
  });
});
