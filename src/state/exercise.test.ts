import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { activityOn } from './exercise';

const r = (date: string, km: number, kcal: number): RunRecord =>
  ({ id: date + km, date, startedAt: 0, endedAt: 0, durationMs: 600_000, distanceM: km * 1000, kcal } as RunRecord);

describe('activityOn', () => {
  it('suma solo las carreras del día', () => {
    const a = activityOn('2026-12-17', [r('2026-12-17', 5, 400), r('2026-12-17', 2, 150), r('2026-12-16', 10, 800)]);
    expect(a).toMatchObject({ kcal: 550, km: 7, runs: 2, minutes: 20 });
    expect(a.strength.sets).toBe(0);
  });
  it('suma fuerza a las kcal pero no a los minutos de carrera', () => {
    const set = { id: 's', date: '2026-12-17', ts: 0, ex: 'pushups' as const, amount: 120, kcal: 48 };
    const a = activityOn('2026-12-17', [r('2026-12-17', 5, 400)], [set]);
    expect(a.kcal).toBe(448);
    expect(a.minutes).toBe(10);
    expect(a.strength).toMatchObject({ sets: 1, eq: 120, valid: true });
  });
});
