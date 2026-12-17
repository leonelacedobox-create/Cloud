import { describe, expect, it } from 'vitest';
import { yearKm } from './yearKm';

const r = (date: string, km: number) => ({ date, distanceM: km * 1000 });

describe('km del año', () => {
  const runs = [r('2025-02-10', 20), r('2025-12-20', 30), r('2026-01-05', 10), r('2026-03-15', 25), r('2026-12-10', 8), r('2026-12-25', 99)];
  it('por mes, total y año anterior a la misma fecha', () => {
    const y = yearKm(runs, '2026-12-17');
    expect(y.months[0]).toBe(10);
    expect(y.months[11]).toBe(8); // lo del 25/12 todavía no pasó
    expect(y.total).toBe(43);
    expect(y.prevToDate).toBe(20);
    expect(y.prevTotal).toBe(50);
    expect(y.bestMonth).toBe(2);
  });
  it('proyección y km por semana', () => {
    const y = yearKm(runs, '2026-12-17');
    expect(y.projected).toBeCloseTo((43 / 351) * 365, 6);
    expect(y.perWeek).toBeCloseTo(43 / (351 / 7), 6);
    expect(yearKm([], '2026-06-01').bestMonth).toBeNull();
  });
});
