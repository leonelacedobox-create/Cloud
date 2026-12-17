import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { bestWeekLoss, brokenBy, heldBy, runRecords } from './records';

const run = (id: string, day: number, km: number, pace: number, b1: number | null, b5: number | null): RunRecord => ({
  id,
  date: `2026-12-${String(day).padStart(2, '0')}`,
  startedAt: day * 1e8,
  endedAt: day * 1e8 + km * pace * 1000,
  durationMs: km * pace * 1000,
  distanceM: km * 1000,
  kcal: 300,
  avgPaceS: pace,
  maxSpeedMs: 4,
  splitsMs: [],
  best1kMs: b1,
  best5kMs: b5,
  route: [],
  source: 'gps',
  kg: 90,
  goal: null,
  targetPaceS: null,
  intervals: null,
});

const R = [run('a', 1, 5, 330, 310_000, 1_650_000), run('b', 3, 8, 340, 300_000, 1_680_000), run('c', 5, 2, 290, 280_000, null)];

describe('records', () => {
  it('récords de carrera', () => {
    const p = runRecords(R);
    expect(p.best1k).toMatchObject({ runId: 'c', value: 280_000 });
    expect(p.best5k).toMatchObject({ runId: 'a', value: 1_650_000 });
    expect(p.longest).toMatchObject({ runId: 'b', value: 8000 });
    expect(p.bestPace).toMatchObject({ runId: 'a', value: 330 }); // c no llega a 3 km
    expect(heldBy(p, 'a').sort()).toEqual(['best5k', 'bestPace']);
    expect(runRecords([]).best1k).toBeNull();
  });
  it('récords rotos por una carrera (no cuenta la primera marca)', () => {
    expect(brokenBy(R, 'a')).toEqual([]);
    expect(brokenBy(R, 'b').map((x) => x.kind)).toEqual(['best1k', 'longest']);
    expect(brokenBy(R, 'c')).toEqual([{ kind: 'best1k', value: 280_000, previous: 300_000 }]);
    expect(brokenBy(R, 'zzz')).toEqual([]);
  });
  it('empate conserva el récord más viejo', () => {
    const p = runRecords([run('x', 1, 5, 300, 300_000, null), run('y', 2, 5, 300, 300_000, null)]);
    expect(p.best1k!.runId).toBe('x');
  });
  it('mejor semana de pérdida', () => {
    const w = [
      { date: '2026-11-30', kg: 100 }, // lunes
      { date: '2026-12-03', kg: 99.2 },
      { date: '2026-12-06', kg: 98.9 }, // semana 1: −1.1
      { date: '2026-12-09', kg: 98.0 },
      { date: '2026-12-13', kg: 97.4 }, // semana 2: −1.5
      { date: '2026-12-16', kg: 97.6 }, // semana 3: +0.2
    ];
    expect(bestWeekLoss(w, '2026-12-17')).toEqual({ kg: 1.5, from: '2026-12-07', to: '2026-12-13' });
    expect(bestWeekLoss(w.slice(0, 1), '2026-12-17')).toBeNull();
  });
});
