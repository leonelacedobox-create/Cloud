import { describe, expect, it } from 'vitest';
import { disciplineIndex, indexTone } from './disciplineIndex';
import type { DayVerdict } from './verdict';

const v = (day: string, status: DayVerdict['status']): DayVerdict => ({
  day, status, logged: true, deficitOk: status === 'ok', trained: status === 'ok', eaten: 0, limit: 1800, burned: 0, kmRun: 0, penaltyKm: 0, reasons: status === 'fail' ? ['noTrain'] : [],
});
const ledger = (xs: [string, DayVerdict['status']][]) => Object.fromEntries(xs.map(([d, s]) => [d, v(d, s)]));

describe('disciplineIndex', () => {
  it('sin días juzgados da null', () => {
    const r = disciplineIndex({}, '2026-12-17', '2026-12-17', null);
    expect(r.total.pct).toBeNull();
    expect(r.delta).toBeNull();
    expect(indexTone(r.total.pct)).toBe('line');
  });

  it('cumplidos sobre cumplidos + fallados, void no cuenta', () => {
    const l = ledger([['2026-12-10', 'ok'], ['2026-12-11', 'fail'], ['2026-12-12', 'ok'], ['2026-12-13', 'void'], ['2026-12-14', 'ok']]);
    const r = disciplineIndex(l, '2026-12-15', '2026-12-10', null);
    expect(r.total).toEqual({ ok: 3, fail: 1, pct: 75 });
    expect(indexTone(75)).toBe('active');
  });

  it('hoy suma sólo si ya está cumplido', () => {
    const l = ledger([['2026-12-10', 'fail']]);
    expect(disciplineIndex(l, '2026-12-11', '2026-12-10', v('2026-12-11', 'fail')).total.pct).toBe(0);
    expect(disciplineIndex(l, '2026-12-11', '2026-12-10', v('2026-12-11', 'ok')).total.pct).toBe(50);
  });

  it('ignora días anteriores al arranque y futuros', () => {
    const l = ledger([['2026-12-01', 'fail'], ['2026-12-10', 'ok'], ['2026-12-20', 'fail']]);
    expect(disciplineIndex(l, '2026-12-15', '2026-12-05', null).total).toEqual({ ok: 1, fail: 0, pct: 100 });
  });

  it('ventana de 30 días y de campaña', () => {
    const l = ledger([['2026-10-01', 'fail'], ['2026-10-02', 'fail'], ['2026-12-01', 'ok'], ['2026-12-16', 'ok']]);
    const r = disciplineIndex(l, '2026-12-17', '2026-09-01', null, '2026-12-10');
    expect(r.total.pct).toBe(50);
    expect(r.last30).toEqual({ ok: 2, fail: 0, pct: 100 });
    expect(r.campaign).toEqual({ ok: 1, fail: 0, pct: 100 });
    expect(indexTone(100)).toBe('ok');
    expect(indexTone(49.9)).toBe('alert');
  });

  it('delta contra ayer', () => {
    const l = ledger([['2026-12-10', 'fail'], ['2026-12-11', 'ok']]);
    // ayer (hasta el 10): 0 %. hoy (hasta el 11): 50 %.
    expect(disciplineIndex(l, '2026-12-12', '2026-12-10', null).delta).toBe(50);
  });
});
