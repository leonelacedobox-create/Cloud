import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { activityOn } from './exercise';

const r = (date: string, km: number, kcal: number): RunRecord =>
  ({ id: date + km, date, startedAt: 0, endedAt: 0, durationMs: 600_000, distanceM: km * 1000, kcal } as RunRecord);

describe('activityOn', () => {
  it('suma solo las carreras del día', () => {
    const a = activityOn('2026-12-17', [r('2026-12-17', 5, 400), r('2026-12-17', 2, 150), r('2026-12-16', 10, 800)]);
    expect(a).toEqual({ kcal: 550, km: 7, runs: 2, minutes: 20 });
  });
});
