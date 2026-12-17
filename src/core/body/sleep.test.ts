import { describe, expect, it } from 'vitest';
import { mergeDay } from '@/core/backup/merge';
import { parseDays } from '@/state/days';
import { hoursBetween, sleepLevel, sleepScore, sleepWeek, type SleepQ } from './sleep';

describe('sueño', () => {
  it('horas por horario, cruzando medianoche', () => {
    expect(hoursBetween('23:30', '07:00')).toBe(7.5);
    expect(hoursBetween('01:10', '06:25')).toBe(5.25);
    expect(hoursBetween('14:00', '15:30')).toBe(1.5);
    expect(hoursBetween('23:00', '23:00')).toBeNull();
    expect(hoursBetween('25:00', '07:00')).toBeNull();
    expect(hoursBetween('', '07:00')).toBeNull();
  });

  it('puntaje: horas hasta 8 y calidad', () => {
    expect(sleepScore(8, 5)).toBe(100);
    expect(sleepScore(4, 1)).toBe(41);
    expect(sleepScore(7, undefined)).toBe(79); // sin calidad cuenta regular
  });

  it('semana: promedio, deuda y nivel', () => {
    const data: Record<string, { h: number | null; q?: SleepQ }> = {
      '2026-12-17': { h: 5, q: 2 },
      '2026-12-16': { h: 6, q: 3 },
      '2026-12-15': { h: 7.5, q: 4 },
      '2026-12-10': { h: 2 }, // fuera de las 7 noches
    };
    const w = sleepWeek((d) => data[d] ?? { h: null }, '2026-12-17');
    expect(w.list).toHaveLength(3);
    expect(w.avgH).toBeCloseTo(6.17, 2);
    expect(w.avgQ).toBe(3);
    expect(w.debtH).toBe(3);
    expect(w.short).toBe(2);
    expect(sleepLevel(w)).toBe('short');
    expect(sleepLevel(sleepWeek(() => ({ h: 5 }), '2026-12-17'))).toBe('debt');
    expect(sleepLevel(sleepWeek(() => ({ h: null }), '2026-12-17'))).toBe('none');
  });

  it('se guarda la calidad válida y viaja en el respaldo', () => {
    const s = parseDays({ '2026-12-17': { sleepH: 7, sleepQ: 4 }, '2026-12-16': { sleepQ: 9 } })!;
    expect(s['2026-12-17']!.sleepQ).toBe(4);
    expect(s['2026-12-16']!.sleepQ).toBeUndefined();
    const d = { food: [], waterMl: 0, sleepH: null, checks: {} } as { food: never[]; waterMl: number; sleepH: number | null; checks: Record<string, boolean>; sleepQ?: number };
    expect(mergeDay({ ...d }, { ...d, sleepH: 7, sleepQ: 2 })).toMatchObject({ sleepH: 7, sleepQ: 2 });
  });
});
