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

describe('deuda en km: castigos del mismo día (baja en combate del add-on de evacuación)', () => {
  it('entra el día del hecho, después de lo que ese día pagó; desde el siguiente se paga corriendo', () => {
    const ledger = { '2026-12-14': fail('2026-12-14', 3) };
    // 15: corre 3 km (paga los 3 del lunes) y en esa misma carrera la atrapan: +2,4 km
    const km: Record<string, number> = { '2026-12-15': 3, '2026-12-16': 1 };
    const d = computeDebt(ledger, (x) => km[x] ?? 0, '2026-12-14', '2026-12-16', 0, { '2026-12-15': 2.4 });
    expect(d.events.map((e) => [e.day, e.kind, e.km])).toEqual([
      ['2026-12-14', 'penalty', 3],
      ['2026-12-15', 'payment', 3],
      ['2026-12-15', 'evac', 2.4],
      ['2026-12-16', 'payment', 1],
    ]);
    expect(d.debtKm).toBe(1.4);
  });

  it('cuenta hoy mismo (no espera al cierre) y genera interés si queda impaga', () => {
    expect(computeDebt({}, () => 0, '2026-12-14', '2026-12-17', 0, { '2026-12-17': 2 }).debtKm).toBe(2);
    expect(computeDebt({}, () => 0, '2026-12-14', '2026-12-22', 0, { '2026-12-17': 2 }).debtKm).toBe(2.4);
    // un día fuera de la misión o en el futuro no cuenta
    expect(computeDebt({}, () => 0, '2026-12-14', '2026-12-17', 0, { '2026-12-10': 5, '2026-12-20': 5 }).debtKm).toBe(0);
  });
});
