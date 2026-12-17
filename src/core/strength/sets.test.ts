import { describe, expect, it } from 'vitest';
import { adjustTarget, bestSet, DEFAULT_SET_PLAN, isNewBest, parseSetPlan, setProgress } from './sets';
import type { StrengthSet } from './strength';

const set = (ex: StrengthSet['ex'], amount: number, ts: number, date = '2026-12-18'): StrengthSet => ({ id: `${ex}${ts}`, date, ts, ex, amount, kcal: 1 });

describe('plan de series', () => {
  it('cuenta series de hoy y cuáles llegaron al objetivo', () => {
    const l = [set('pushups', 15, 3), set('pushups', 12, 1), set('pushups', 20, 2), set('pushups', 40, 0, '2026-12-17'), set('squats', 20, 4)];
    const p = setProgress(l, '2026-12-18', 'pushups', DEFAULT_SET_PLAN);
    expect(p.done).toEqual([12, 20, 15]);
    expect(p.hit).toBe(2);
    expect(p.complete).toBe(false);
    expect(p.nextN).toBe(4);
    const p2 = setProgress([...l, set('pushups', 15, 5), set('pushups', 10, 6), set('pushups', 16, 7)], '2026-12-18', 'pushups', DEFAULT_SET_PLAN);
    expect(p2.complete).toBe(true);
    expect(p2.hit).toBe(4);
  });
  it('ajusta con pasos y topes; la plancha va de a 15 s', () => {
    expect(adjustTarget(DEFAULT_SET_PLAN, 'pushups', 'reps', 1).pushups.reps).toBe(20);
    expect(adjustTarget(DEFAULT_SET_PLAN, 'plank', 'reps', -1).plank.reps).toBe(45);
    let p = DEFAULT_SET_PLAN;
    for (let i = 0; i < 20; i++) p = adjustTarget(p, 'squats', 'sets', -1);
    expect(p.squats.sets).toBe(1);
  });
  it('lo guardado roto vuelve al default por ejercicio', () => {
    const p = parseSetPlan({ pushups: { sets: 5, reps: 25 }, squats: { sets: 0, reps: 20 }, plank: 'x' });
    expect(p.pushups).toEqual({ sets: 5, reps: 25 });
    expect(p.squats).toEqual(DEFAULT_SET_PLAN.squats);
    expect(p.plank).toEqual(DEFAULT_SET_PLAN.plank);
  });
  it('récord: supera la mejor serie anterior; la primera no cuenta', () => {
    const l = [set('pushups', 30, 1), set('pushups', 25, 2)];
    expect(bestSet(l, 'pushups')).toEqual({ amount: 30, date: '2026-12-18' });
    expect(isNewBest(l, 'pushups', 31, 10)).toBe(true);
    expect(isNewBest(l, 'pushups', 30, 10)).toBe(false);
    expect(isNewBest([], 'pushups', 50, 10)).toBe(false);
  });
});
