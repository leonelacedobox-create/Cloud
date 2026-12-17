import { describe, expect, it } from 'vitest';
import { monthKm } from './monthKm';

const r = (date: string, km: number) => ({ date, distanceM: km * 1000, kcal: km * 80 });

describe('km del mes', () => {
  const runs = [r('2026-11-03', 5), r('2026-11-10', 6), r('2026-11-20', 8), r('2026-11-28', 10), r('2026-12-02', 5), r('2026-12-09', 7), r('2026-12-16', 4), r('2026-12-20', 9)];
  it('suma el mes hasta hoy y compara con el anterior al mismo día', () => {
    const k = monthKm(runs, '2026-12-17');
    expect(k.km).toBe(16);
    expect(k.runs).toBe(3);
    expect(k.daily[1]).toBe(5);
    expect(k.prevToDate).toBe(11);
    expect(k.prevTotal).toBe(29);
    expect(k.daysInMonth).toBe(31);
    expect(k.projected).toBeCloseTo((16 / 17) * 31, 6);
  });
  it('meta del mes desde las 4 semanas previas (+15 %, mínimo 10/semana)', () => {
    const k = monthKm(runs, '2026-12-17');
    // 4 semanas antes del 1/12: 6 + 8 + 10 = 24 km → 6/sem → mínimo 10/sem → 10·31/7 = 44
    expect(k.target).toBe(44);
    expect(k.perDayNeeded).toBeCloseTo((44 - 16) / 15, 6);
  });
  it('enero contra diciembre del año anterior', () => {
    const k = monthKm([r('2025-12-05', 3), r('2026-01-03', 2)], '2026-01-10');
    expect(k.km).toBe(2);
    expect(k.prevToDate).toBe(3);
  });
});
