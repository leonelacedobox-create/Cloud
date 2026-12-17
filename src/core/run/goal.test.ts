import { describe, expect, it } from 'vitest';
import { fmtGoal, goalFromUser, goalProgress, goalToUser, isGoal } from './goal';

describe('meta de sesión', () => {
  it('conversión de unidades', () => {
    expect(goalFromUser('distance', 5)).toEqual({ type: 'distance', value: 5000 });
    expect(goalFromUser('time', 30)).toEqual({ type: 'time', value: 1_800_000 });
    expect(goalToUser({ type: 'kcal', value: 400 })).toBe(400);
    expect(fmtGoal({ type: 'distance', value: 7500 })).toBe('7.5 KM');
    expect(fmtGoal({ type: 'time', value: 1_800_000 })).toBe('30 MIN');
  });
  it('progreso', () => {
    expect(goalProgress({ type: 'distance', value: 5000 }, 2500, 0, 0)).toEqual({ fraction: 0.5, done: false, remaining: 2500 });
    expect(goalProgress({ type: 'kcal', value: 300 }, 0, 0, 310).done).toBe(true);
    expect(goalProgress({ type: 'time', value: 60_000 }, 0, 15_000, 0).remaining).toBe(45_000);
  });
  it('valida', () => {
    expect(isGoal({ type: 'time', value: 1 })).toBe(true);
    expect(isGoal({ type: 'x', value: 1 })).toBe(false);
    expect(isGoal({ type: 'time', value: 0 })).toBe(false);
  });
});
