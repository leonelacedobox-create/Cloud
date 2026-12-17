import { describe, expect, it } from 'vitest';
import { evaluateDay, type DayFacts } from './verdict';
import { isWeekendDay, shieldEve, shieldLimit, shieldOn } from './weekendShield';

const facts = (o: Partial<DayFacts> = {}): DayFacts => ({
  day: '2026-12-19', eaten: 0, foodEntries: 0, limit: 1800, burned: 0, kmRun: 0, minutesTrained: 0, strengthSessions: 0, stepsChecked: false, bodyKg: 90, ...o,
});

describe('escudo de fin de semana', () => {
  it('viernes, sábado y domingo', () => {
    // 2026-12-18 viernes … 2026-12-21 lunes
    expect(['2026-12-17', '2026-12-18', '2026-12-19', '2026-12-20', '2026-12-21'].map(isWeekendDay)).toEqual([false, true, true, true, false]);
    expect(shieldEve('2026-12-17')).toBe(true);
  });
  it('no rige para atrás ni apagado', () => {
    expect(shieldOn('2026-12-19', '2026-12-17')).toBe(true);
    expect(shieldOn('2026-12-12', '2026-12-17')).toBe(false);
    expect(shieldOn('2026-12-19', null)).toBe(false);
  });
  it('límite −10 %', () => expect(shieldLimit(1805)).toBe(1625));
  it('castigo doble y marca en el veredicto', () => {
    const plain = evaluateDay(facts());
    const strict = evaluateDay(facts({ shield: true }));
    expect(plain.penaltyKm).toBe(8);
    expect(strict.penaltyKm).toBe(16);
    expect(strict.shield).toBe(true);
    expect(plain.shield).toBeUndefined();
  });
  it('día cumplido con escudo no tiene castigo', () => {
    const v = evaluateDay(facts({ shield: true, eaten: 1500, foodEntries: 3, kmRun: 5 }));
    expect(v.status).toBe('ok');
    expect(v.penaltyKm).toBe(0);
  });
});
