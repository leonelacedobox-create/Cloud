import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import type { StrengthSet } from '@/core/strength/strength';
import { fitnessIndex, fmtMetric, improvement, indexLevel } from './fitnessIndex';

const run = (date: string, km: number, paceS: number, o: Partial<RunRecord> = {}): RunRecord =>
  ({
    id: `${date}-${km}`,
    date,
    startedAt: Date.parse(`${date}T10:00:00Z`),
    endedAt: 0,
    durationMs: km * paceS * 1000,
    distanceM: km * 1000,
    kcal: 0,
    avgPaceS: paceS,
    maxSpeedMs: 0,
    splitsMs: [],
    best1kMs: km >= 1 ? (paceS - 20) * 1000 : null,
    best5kMs: null,
    route: [],
    source: 'gps',
    kg: 80,
    goal: null,
    targetPaceS: null,
    intervals: null,
    ...o,
  }) as RunRecord;
const set = (date: string, ex: StrengthSet['ex'], amount: number): StrengthSet => ({ id: `${date}${ex}${amount}`, date, ts: Date.parse(`${date}T12:00:00Z`), ex, amount, kcal: 0 });

describe('índice de mejora física', () => {
  it('mejora relativa con tope y sentido', () => {
    expect(improvement(400, 360, true)).toBe(10); // ritmo: bajar es mejorar
    expect(improvement(20, 30, false)).toBe(50);
    expect(improvement(20, 40, false)).toBe(50); // topado
    expect(improvement(20, 15, false)).toBe(-25);
    expect(improvement(0, 5, false)).toBe(0);
  });

  it('antes de cerrar el segundo mes sólo mide la base', () => {
    const fi = fitnessIndex([run('2026-11-01', 3, 400), run('2026-11-05', 4, 390)], [set('2026-11-02', 'pushups', 15)], '2026-11-20')!;
    expect(fi.ready).toBe(false);
    expect(fi.firstEnd).toBe('2026-11-28');
    expect(fi.waitDays).toBe(36); // la ventana actual arranca después del 28/11 → el 26/12
    expect(fi.base.map((b) => b.id)).toEqual(['pace', 'best1k', 'volume', 'pushups']);
    expect(fi.index).toBeNull();
    expect(fitnessIndex([], [], '2026-11-20')).toBeNull();
  });

  it('compara el último mes contra el primero', () => {
    const runs = [
      run('2026-09-01', 3, 420),
      run('2026-09-08', 3, 410), // primer mes: ritmo ~415, mejor km 390, 6 km en 4 semanas
      run('2026-12-01', 5, 380),
      run('2026-12-10', 5, 370), // ahora: ritmo 375, mejor km 350, 10 km
    ];
    const sets = [set('2026-09-02', 'pushups', 10), set('2026-12-05', 'pushups', 20), set('2026-12-05', 'plank', 60)];
    const fi = fitnessIndex(runs, sets, '2026-12-17')!;
    expect(fi.ready).toBe(true);
    const by = Object.fromEntries(fi.metrics.map((m) => [m.id, m.pct]));
    expect(by.pace).toBeCloseTo(9.6, 1);
    expect(by.best1k).toBeCloseTo(10.3, 1);
    expect(by.volume).toBeCloseTo(50, 1); // 6 → 10 km = +66 % topado
    expect(by.pushups).toBe(50); // +100 % topado
    expect(by.plank).toBeUndefined(); // sin base no se compara
    expect(fi.index).toBe(Math.round(100 + (9.6 + 10.3 + 50 + 50) / 4));
    expect(indexLevel(fi.index!)).toBe('strong');
  });

  it('las pruebas de esfuerzo entran como VO₂: primera contra última', () => {
    const t = (date: string, ms: number) => run(date, 1, ms / 1000, { test: 'km1', splitsMs: [ms] });
    const fi = fitnessIndex([t('2026-09-01', 300_000), t('2026-12-12', 270_000)], [], '2026-12-17')!;
    const vo2 = fi.metrics.find((m) => m.id === 'vo2')!;
    expect(vo2.first).toBe(43.5);
    expect(vo2.now).toBeCloseTo(47.9, 1);
    expect(vo2.pct).toBeGreaterThan(9);
  });

  it('formato', () => {
    expect(fmtMetric('pace', 375.4)).toBe('6:15');
    expect(fmtMetric('volume', 7.25)).toBe('7.3');
    expect(fmtMetric('plank', 61)).toBe('61 s');
    expect(indexLevel(97)).toBe('down');
    expect(indexLevel(101)).toBe('flat');
  });
});
