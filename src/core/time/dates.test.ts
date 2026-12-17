import { describe, expect, it } from 'vitest';
import { addDays, dayKey, daysBetween, endOfDay, fmtDay, isDayKey, parseDayKey, weekStart } from './dates';

describe('dates', () => {
  it('dayKey / parseDayKey son inversas', () => {
    expect(dayKey(parseDayKey('2026-03-09'))).toBe('2026-03-09');
    expect(dayKey(new Date(2026, 0, 5, 23, 30))).toBe('2026-01-05');
  });
  it('valida claves de día', () => {
    expect(isDayKey('2026-02-28')).toBe(true);
    expect(isDayKey('2026-02-30')).toBe(false);
    expect(isDayKey('26-2-1')).toBe(false);
  });
  it('suma días cruzando meses y años', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });
  it('cuenta días calendario', () => {
    expect(daysBetween('2026-12-17', '2027-01-17')).toBe(31);
    expect(daysBetween('2026-12-17', '2026-12-10')).toBe(-7);
  });
  it('fin del día y formato', () => {
    const e = endOfDay('2026-12-17');
    expect([e.getHours(), e.getMinutes()]).toEqual([23, 59]);
    expect(fmtDay('2026-12-17')).toBe('17/12/2026');
  });
  it('semana empieza el lunes', () => {
    expect(weekStart('2026-12-17')).toBe('2026-12-14'); // jueves → lunes
    expect(weekStart('2026-12-20')).toBe('2026-12-14'); // domingo → lunes
    expect(weekStart('2026-12-14')).toBe('2026-12-14');
  });
});
