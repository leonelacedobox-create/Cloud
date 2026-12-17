import { describe, expect, it } from 'vitest';
import { checklist, waterGoalMl } from './checklist';

describe('checklist', () => {
  it('agua objetivo por peso', () => {
    expect(waterGoalMl(90)).toBe(3250);
    expect(waterGoalMl(70)).toBe(2500);
  });
  it('ítems y estado', () => {
    const c = checklist({ waterMl: 3300, waterGoalMl: 3250, trained: true, deficitOk: false, sleepH: 6.5 });
    expect(c.map((x) => x.done)).toEqual([true, true, false, false]);
    expect(c[3]!.detail).toBe('6:30 h');
  });
});
