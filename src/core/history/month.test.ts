import { describe, expect, it } from 'vitest';
import type { DayVerdict } from '@/core/discipline/verdict';
import { daysInMonth, isMonthKey, monthLabel, monthView, shiftMonth } from './month';

const v = (day: string, status: DayVerdict['status'], extra: Partial<DayVerdict> = {}): DayVerdict => ({
  day,
  status,
  logged: true,
  deficitOk: status === 'ok',
  trained: true,
  eaten: 0,
  limit: 1500,
  burned: 0,
  kmRun: 0,
  penaltyKm: 0,
  reasons: [],
  ...extra,
});

const ledger = {
  '2026-12-02': v('2026-12-02', 'ok', { kmRun: 6 }),
  '2026-12-03': v('2026-12-03', 'fail', { reasons: ['noLog'] }),
  '2026-12-04': v('2026-12-04', 'fail', { reasons: ['noLog', 'noTrain'] }),
  '2026-12-20': v('2026-12-20', 'ok'),
};
const runs = [
  { date: '2026-11-30', distanceM: 3000 },
  { date: '2026-12-02', distanceM: 6000 },
  { date: '2026-12-02', distanceM: 1500 },
  { date: '2026-12-20', distanceM: 5000 },
];
const weights = [
  { date: '2026-11-28', kg: 90 },
  { date: '2026-12-05', kg: 89.4 },
  { date: '2026-12-15', kg: 88.6 },
  { date: '2026-12-18', kg: 88 },
];
const base = { ledger, today: '2026-12-17', start: '2026-12-01', runs, weights };

describe('calendario mensual', () => {
  it('aritmética de meses', () => {
    expect(shiftMonth('2026-12', 1)).toBe('2027-01');
    expect(shiftMonth('2026-01', -1)).toBe('2025-12');
    expect(shiftMonth('2026-03', -15)).toBe('2024-12');
    expect(daysInMonth('2024-02')).toBe(29);
    expect(daysInMonth('2026-02')).toBe(28);
    expect(daysInMonth('2026-12')).toBe(31);
    expect(monthLabel('2026-12')).toBe('Diciembre 2026');
    expect(isMonthKey('2026-12')).toBe(true);
    expect(isMonthKey('2026-13')).toBe(false);
    expect(isMonthKey('2026-1')).toBe(false);
  });

  it('grilla de lunes a domingo con relleno fuera del mes', () => {
    const m = monthView('2026-12', base);
    expect(m.weeks).toHaveLength(5);
    expect(m.weeks.every((w) => w.length === 7)).toBe(true);
    expect(m.weeks[0]![0]).toMatchObject({ day: '2026-11-30', inMonth: false });
    expect(m.weeks[0]![1]).toMatchObject({ day: '2026-12-01', inMonth: true, state: 'none' });
    expect(m.weeks[4]![6]).toMatchObject({ day: '2027-01-03', inMonth: false });
    const feb = monthView('2026-02', base);
    expect(feb.weeks[0]![6]!.day).toBe('2026-02-01');
    expect(feb.weeks.flat().filter((c) => c.inMonth)).toHaveLength(28);
  });

  it('cada día lleva su veredicto, km y pesaje', () => {
    const cells = new Map(monthView('2026-12', base).weeks.flat().map((c) => [c.day, c]));
    expect(cells.get('2026-12-02')).toMatchObject({ state: 'ok-hi', km: 7.5, runs: 2, kg: null });
    expect(cells.get('2026-12-03')!.state).toBe('fail');
    expect(cells.get('2026-12-04')!.state).toBe('fail-hi');
    expect(cells.get('2026-12-05')!.kg).toBe(89.4);
    expect(cells.get('2026-12-17')!.state).toBe('today');
    expect(cells.get('2026-12-20')).toMatchObject({ state: 'future', km: 5 });
  });

  it('el resumen ignora el futuro y lo que cae fuera del mes', () => {
    const s = monthView('2026-12', base).stats;
    expect(s).toMatchObject({ ok: 1, fail: 2, km: 7.5, runs: 2, weighs: 2, kgDelta: -1.4 });
    expect(s.rate).toBeCloseTo(1 / 3);
  });

  it('cambio de peso: contra el pesaje anterior al mes, o el primero del mes', () => {
    const inMonth = weights.slice(1, 3);
    expect(monthView('2026-12', { ...base, weights: inMonth }).stats.kgDelta).toBe(-0.8);
    expect(monthView('2026-12', { ...base, weights: inMonth.slice(0, 1) }).stats.kgDelta).toBeNull();
    expect(monthView('2026-11', { ...base, weights: inMonth }).stats).toMatchObject({ kgDelta: null, ok: 0, fail: 0, rate: null, km: 3 });
  });
});
