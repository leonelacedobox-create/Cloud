import { describe, expect, it } from 'vitest';
import { addDays, daysBetween, weekStart } from './dates';
import { lastOnOrBefore, onDate } from './byDate';

describe('índices por fecha', () => {
  const list = [
    { date: '2026-12-01', v: 1 },
    { date: '2026-12-03', v: 2 },
    { date: '2026-12-03', v: 3 },
    { date: '2026-12-09', v: 4 },
  ];
  it('onDate agrupa y memoiza por referencia', () => {
    expect(onDate(list, '2026-12-03').map((x) => x.v)).toEqual([2, 3]);
    expect(onDate(list, '2026-12-02')).toEqual([]);
    expect(onDate(list, '2026-12-03')).toBe(onDate(list, '2026-12-03'));
    const copy = [...list, { date: '2026-12-02', v: 5 }];
    expect(onDate(copy, '2026-12-02')).toHaveLength(1);
  });
  it('lastOnOrBefore = búsqueda binaria', () => {
    expect(lastOnOrBefore(list, '2026-11-30')).toBeUndefined();
    expect(lastOnOrBefore(list, '2026-12-01')!.v).toBe(1);
    expect(lastOnOrBefore(list, '2026-12-05')!.v).toBe(3);
    expect(lastOnOrBefore(list, '2027-01-01')!.v).toBe(4);
    expect(lastOnOrBefore([], '2027-01-01')).toBeUndefined();
  });
});

describe('aritmética de calendario', () => {
  it('cruza meses, años, bisiestos y cambios de horario', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2028-02-28', 1)).toBe('2028-02-29');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(addDays('2026-10-04', 1)).toBe('2026-10-05'); // DST Argentina histórico / otros
    expect(addDays('2026-03-29', 1)).toBe('2026-03-30'); // DST Europa
    expect(daysBetween('2026-01-01', '2027-01-01')).toBe(365);
    expect(daysBetween('2026-03-30', '2026-03-28')).toBe(-2);
    expect(weekStart('2026-12-17')).toBe('2026-12-14'); // jueves → lunes
    expect(weekStart('2026-12-20')).toBe('2026-12-14'); // domingo
    expect(weekStart('2026-12-14')).toBe('2026-12-14');
  });
});
