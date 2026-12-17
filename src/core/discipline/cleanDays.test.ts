import { describe, expect, it } from 'vitest';
import { isJunk, looksJunk } from '@/core/food/junk';
import { cleanDays } from './cleanDays';
import type { DayVerdict } from './verdict';

const v = (day: string, o: Partial<DayVerdict> = {}): DayVerdict => ({
  day, status: 'ok', logged: true, deficitOk: true, trained: true, eaten: 1500, limit: 1800, burned: 0, kmRun: 3, penaltyKm: 0, reasons: [], ...o,
});

describe('chatarra', () => {
  it('se deduce del nombre, sin tildes', () => {
    expect(looksJunk('Pizza muzza 2 porciones')).toBe(true);
    expect(looksJunk('HAMBURGUESA casera')).toBe(true);
    expect(looksJunk('Pechuga 150 g')).toBe(false);
    expect(looksJunk(undefined)).toBe(false);
  });
  it('la marca explícita manda', () => {
    expect(isJunk({ label: 'Pizza', junk: false })).toBe(false);
    expect(isJunk({ label: 'Ensalada', junk: true })).toBe(true);
  });
});

describe('días limpios', () => {
  const ledger = {
    '2026-12-10': v('2026-12-10'),
    '2026-12-11': v('2026-12-11', { status: 'fail', deficitOk: false, reasons: ['over'] }),
    '2026-12-12': v('2026-12-12'),
    '2026-12-13': v('2026-12-13', { status: 'void' }),
    '2026-12-14': v('2026-12-14'),
    '2026-12-15': v('2026-12-15', { status: 'fail', trained: false, reasons: ['noTrain'] }),
    '2026-12-16': v('2026-12-16'),
  };
  it('sin entrenar sigue siendo limpio; pasarse o chatarra corta; void no corta', () => {
    const r = cleanDays(ledger, (d) => d === '2026-12-12', '2026-12-10', '2026-12-17', null);
    // 10 limpio, 11 pasado, 12 chatarra, 13 void, 14-16 limpios (15 falló por entreno pero comió limpio)
    expect(r).toMatchObject({ current: 3, best: 3, total: 4, todayClean: false });
  });
  it('hoy suma si va limpio', () => {
    const r = cleanDays(ledger, () => false, '2026-12-10', '2026-12-17', v('2026-12-17'));
    expect(r.current).toBe(5);
    expect(r.todayClean).toBe(true);
  });
  it('día sin registro corta', () => {
    const r = cleanDays({ '2026-12-10': v('2026-12-10'), '2026-12-11': v('2026-12-11', { logged: false, deficitOk: false, status: 'fail' }) }, () => false, '2026-12-10', '2026-12-12', null);
    expect(r.current).toBe(0);
    expect(r.best).toBe(1);
  });
});
