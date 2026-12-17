import { describe, expect, it } from 'vitest';
import { computeDebt } from './debt';
import type { DayVerdict } from './verdict';

const fail = (day: string, km: number): DayVerdict => ({
  day,
  status: 'fail',
  logged: true,
  deficitOk: false,
  trained: false,
  eaten: 0,
  limit: 0,
  burned: 0,
  kmRun: 0,
  penaltyKm: km,
  reasons: ['noTrain'],
});

describe('deuda en km', () => {
  it('el castigo entra al cerrar el día y se paga corriendo después', () => {
    // 2026-12-14 es lunes
    const ledger = { '2026-12-14': fail('2026-12-14', 3) };
    const km: Record<string, number> = { '2026-12-14': 0, '2026-12-15': 2 };
    const d = computeDebt(ledger, (x) => km[x] ?? 0, '2026-12-14', '2026-12-16');
    expect(d.debtKm).toBe(1);
    expect(d.dueDay).toBe('2026-12-20');
    expect(d.events.map((e) => e.kind)).toEqual(['penalty', 'payment']);
  });

  it('correr antes de fallar no prepaga', () => {
    const ledger = { '2026-12-15': fail('2026-12-15', 3) };
    const d = computeDebt(ledger, (x) => (x === '2026-12-14' ? 10 : 0), '2026-12-14', '2026-12-16');
    expect(d.debtKm).toBe(3);
  });

  it('impaga el lunes → +20% y semana vencida', () => {
    const ledger = { '2026-12-18': fail('2026-12-18', 5) };
    const d = computeDebt(ledger, () => 0, '2026-12-14', '2026-12-22');
    expect(d.debtKm).toBe(6);
    expect(d.overdueWeeks).toBe(1);
  });

  it('solo pagan los km por encima del mínimo diario', () => {
    const ledger = { '2026-12-14': fail('2026-12-14', 3) };
    const d = computeDebt(ledger, (x) => (x === '2026-12-15' ? 5 : 0), '2026-12-14', '2026-12-15', 4);
    expect(d.debtKm).toBe(2);
  });
});
