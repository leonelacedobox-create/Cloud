import { describe, expect, it } from 'vitest';
import { parseSet, repEquivalent, setKcal, strengthDay, validSetAmount, type StrengthSet } from './strength';

const s = (ex: StrengthSet['ex'], amount: number, date = '2026-12-17'): StrengthSet => ({ id: ex + amount, date, ts: 0, ex, amount, kcal: setKcal(ex, amount, 90) });

describe('strength', () => {
  it('kcal por MET', () => {
    // 50 flexiones × 2 s = 100 s; 8 MET × 90 kg × 100/3600 h = 20 kcal
    expect(setKcal('pushups', 50, 90)).toBeCloseTo(20, 6);
    expect(setKcal('plank', 90, 90)).toBeCloseTo((4 * 90 * 90) / 3600, 6);
  });
  it('equivalencia y validación', () => {
    expect(repEquivalent('squats', 30)).toBe(30);
    expect(repEquivalent('plank', 60)).toBe(30);
    expect(validSetAmount('pushups', 0)).toBe(false);
    expect(validSetAmount('pushups', 2.5)).toBe(false);
    expect(validSetAmount('pushups', 600)).toBe(false);
    expect(validSetAmount('plank', 600)).toBe(true);
  });
  it('resumen del día y umbral de 100 equivalentes', () => {
    const sets = [s('pushups', 30), s('squats', 40), s('plank', 40), s('situps', 50, '2026-12-16')];
    const d = strengthDay(sets, '2026-12-17');
    expect(d.sets).toBe(3);
    expect(d.eq).toBe(90);
    expect(d.valid).toBe(false);
    expect(d.byEx).toEqual({ pushups: 30, situps: 0, squats: 40, plank: 40 });
    expect(d.minutes).toBeCloseTo((60 + 100 + 40) / 60, 6);
    expect(strengthDay([...sets, s('situps', 10)], '2026-12-17').valid).toBe(true);
  });
  it('parse', () => {
    expect(parseSet({ id: 'a', date: '2026-12-17', ts: 1, ex: 'plank', amount: 60, kcal: 5 })).not.toBeNull();
    expect(parseSet({ id: 'a', date: '2026-12-17', ts: 1, ex: 'burpees', amount: 60, kcal: 5 })).toBeNull();
  });
});
