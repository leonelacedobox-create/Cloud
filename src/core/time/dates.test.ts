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

describe('memoria de fechas (rendimiento)', async () => {
  const { addDays, daysBetween, isDayKey } = await import('./dates');
  it('sigue exacta después de vaciarse por tamaño (más de 20 000 días distintos)', () => {
    let k = '1950-01-01';
    for (let i = 0; i < 25_000; i++) k = addDays(k, 1);
    expect(k).toBe('2018-06-13');
    expect(daysBetween('1950-01-01', k)).toBe(25_000);
    expect(addDays('2024-02-28', 1)).toBe('2024-02-29');
    expect(addDays('2025-02-28', 1)).toBe('2025-03-01');
    expect(addDays('2026-03-29', -1)).toBe('2026-03-28');
  });
  it('isDayKey recuerda las válidas y nunca acepta una inválida', () => {
    for (let i = 0; i < 3; i++) {
      expect(isDayKey('2026-12-17')).toBe(true);
      expect(isDayKey('2026-02-30')).toBe(false);
      expect(isDayKey('2026-1-05')).toBe(false);
      expect(isDayKey(20261217)).toBe(false);
    }
  });
});
