import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { addDays } from '@/core/time/dates';
import { bucketOf, pearson, sleepPerf, sleepVerdict, strengthOf } from './sleepPerf';

const run = (date: string, km: number, paceS: number): RunRecord =>
  ({ id: date + km, date, startedAt: Date.parse(`${date}T10:00:00Z`), endedAt: 0, durationMs: km * paceS * 1000, distanceM: km * 1000, kcal: 0, avgPaceS: paceS, maxSpeedMs: 0, splitsMs: [], best1kMs: null, best5kMs: null, route: [], source: 'gps', kg: 80, goal: null, targetPaceS: null, intervals: null }) as RunRecord;

const T = '2026-12-17';

describe('sueño vs rendimiento', () => {
  it('pearson', () => {
    expect(pearson([1, 2, 3, 4], [2, 4, 6, 8])).toBe(1);
    expect(pearson([1, 2, 3, 4], [8, 6, 4, 2])).toBe(-1);
    expect(pearson([1, 1, 1], [1, 2, 3])).toBeNull();
    expect(strengthOf(0.42)).toBe('moderada');
    expect(bucketOf(5.5)).toBe('short');
    expect(bucketOf(6.5)).toBe('mid');
    expect(bucketOf(7)).toBe('good');
  });

  it('dormir bien = más rápido que tu media; dormir poco = más lento', () => {
    const runs: RunRecord[] = [];
    const sleep = new Map<string, number>();
    // base estable a 6:00/km cada 2 días; las noches alternan 8 h (corre a 5:45) y 5 h (corre a 6:15)
    for (let i = 60; i >= 0; i -= 2) {
      const d = addDays(T, -i);
      const good = (i / 2) % 2 === 0;
      sleep.set(d, good ? 8 : 5);
      runs.push(run(d, 5, good ? 345 : 375));
    }
    const p = sleepPerf({ runs, today: T, sleepOn: (d) => sleep.get(d) ?? null, trainedOn: (d) => runs.some((r) => r.date === d) });
    expect(p.pairs.length).toBeGreaterThanOrEqual(25);
    const good = p.buckets.find((b) => b.b === 'good')!;
    const short = p.buckets.find((b) => b.b === 'short')!;
    expect(good.gainS!).toBeGreaterThan(10);
    expect(short.gainS!).toBeLessThan(-10);
    expect(p.edgeS!).toBeGreaterThanOrEqual(25);
    expect(p.r!).toBeGreaterThan(0.9);
    expect(sleepVerdict(p)).toMatch(/s\/km más rápido/);
    expect(good.trained / good.nights).toBe(1);
  });

  it('sin base o con pocas carreras no concluye', () => {
    const runs = [run('2026-12-10', 5, 360), run('2026-12-12', 5, 350), run('2026-12-14', 5, 340)];
    const p = sleepPerf({ runs, today: T, sleepOn: () => 7, trainedOn: () => false });
    expect(p.pairs).toHaveLength(1); // sólo la del 14 tiene 2 carreras previas
    expect(p.r).toBeNull();
    expect(sleepVerdict(p)).toMatch(/Faltan datos: 1\/5/);
  });

  it('días entrenados por grupo (hoy no cuenta)', () => {
    const sleep = (d: string) => (d === T ? 4 : d >= '2026-12-10' ? (d.endsWith('1') || d.endsWith('3') || d.endsWith('5') ? 5 : 8) : null);
    const trained = (d: string) => sleep(d) === 8;
    const p = sleepPerf({ runs: [], today: T, sleepOn: sleep, trainedOn: trained });
    expect(p.buckets.find((b) => b.b === 'short')).toMatchObject({ nights: 3, trained: 0 });
    expect(p.buckets.find((b) => b.b === 'good')).toMatchObject({ nights: 4, trained: 4 });
    expect(p.edgeTrainPts).toBe(100);
  });
});

describe('rendimiento con historial largo', () => {
  it('1000 carreras y 90 noches: lineal, no una cuenta de fechas por carrera y por día', () => {
    const runs: RunRecord[] = [];
    for (let i = 0; i < 1000; i++) runs.push(run(addDays('2026-12-17', -Math.floor(i / 3)), 5, 330 + (i % 40)));
    runs.sort((a, b) => a.startedAt - b.startedAt);
    const t = performance.now();
    const r = sleepPerf({ runs, sleepOn: (d) => 5 + (d.charCodeAt(9) % 4), trainedOn: () => true, today: '2026-12-17' });
    expect(performance.now() - t).toBeLessThan(250);
    expect(r.buckets.reduce((a, b) => a + b.runs, 0)).toBeGreaterThan(50);
  });
});
