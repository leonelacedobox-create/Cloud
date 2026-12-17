import { describe, expect, it } from 'vitest';
import { cellState, heatmap } from './heatmap';
import type { DayVerdict } from './verdict';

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

describe('heatmap', () => {
  it('estados de celda', () => {
    const t = '2026-12-17';
    const s = '2026-12-01';
    expect(cellState(undefined, '2026-12-18', t, s)).toBe('future');
    expect(cellState(undefined, t, t, s)).toBe('today');
    expect(cellState(v('2026-11-30', 'ok'), '2026-11-30', t, s)).toBe('none');
    expect(cellState(undefined, '2026-12-05', t, s)).toBe('none');
    expect(cellState(v('x', 'void'), '2026-12-05', t, s)).toBe('none');
    expect(cellState(v('x', 'ok'), '2026-12-05', t, s)).toBe('ok');
    expect(cellState(v('x', 'ok', { kmRun: 6 }), '2026-12-05', t, s)).toBe('ok-hi');
    expect(cellState(v('x', 'fail', { reasons: ['over'] }), '2026-12-05', t, s)).toBe('fail');
    expect(cellState(v('x', 'fail', { reasons: ['over', 'noTrain'] }), '2026-12-05', t, s)).toBe('fail-hi');
  });
  it('grilla lunes→domingo que termina en la semana de hoy, con stats', () => {
    const ledger = {
      '2026-12-14': v('2026-12-14', 'ok'),
      '2026-12-15': v('2026-12-15', 'fail', { reasons: ['noLog'] }),
      '2026-12-16': v('2026-12-16', 'ok', { kmRun: 8 }),
    };
    const h = heatmap(ledger, '2026-12-17', '2026-12-14', 4);
    expect(h.weeks).toHaveLength(4);
    expect(h.weeks[0]![0]!.day).toBe('2026-11-23'); // lunes
    const last = h.weeks[3]!;
    expect(last.map((c) => c.state)).toEqual(['ok', 'fail', 'ok-hi', 'today', 'future', 'future', 'future']);
    expect(h.stats).toEqual({ ok: 2, fail: 1, rate: 2 / 3 });
    expect(h.months.map((m) => m.label)).toEqual(['NOV', 'DIC']);
    // mes parcial al inicio: col 0 = 31/08, col 1 = 07/09 → queda SEP
    const y = heatmap({}, '2026-12-17', '2026-12-01', 16);
    expect(y.weeks[0]![0]!.day).toBe('2026-08-31');
    expect(y.months.map((m) => m.label)).toEqual(['SEP', 'OCT', 'NOV', 'DIC']);
  });
});
