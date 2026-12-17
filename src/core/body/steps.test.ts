import { describe, expect, it } from 'vitest';
import { mergeDay } from '@/core/backup/merge';
import { parseDays } from '@/state/days';
import { avgSteps, clampSteps, stepsKm, walkKcal } from './steps';

describe('pasos', () => {
  it('km y kcal de caminar, sin contar lo corrido', () => {
    expect(stepsKm(10_000, 180)).toBeCloseTo(7.47, 2);
    expect(walkKcal(10_000, 0, 90, 180)).toBe(336);
    expect(walkKcal(10_000, 5, 90, 180)).toBe(111);
    expect(walkKcal(5_000, 10, 90, 180)).toBe(0);
  });
  it('topes y promedio de días con registro', () => {
    expect(clampSteps(-5)).toBe(0);
    expect(clampSteps(250_000)).toBe(100_000);
    expect(avgSteps([8000, undefined, 12000, 0])).toBe(10000);
    expect(avgSteps([undefined])).toBeNull();
  });
  it('se guardan en el día y se combinan con el mayor', () => {
    const d = parseDays({ '2026-12-18': { food: [], waterMl: 0, sleepH: null, checks: {}, steps: 12345.6 } })!;
    expect(d['2026-12-18']?.steps).toBe(12346);
    const base: { food: never[]; waterMl: number; sleepH: null; checks: Record<string, boolean>; steps?: number } = { food: [], waterMl: 0, sleepH: null, checks: {} };
    expect(mergeDay({ ...base, steps: 8000 }, { ...base, steps: 11000 }).steps).toBe(11000);
    expect(mergeDay(base, base).steps).toBeUndefined();
  });
});
