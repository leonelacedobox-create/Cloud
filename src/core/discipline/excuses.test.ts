import { describe, expect, it } from 'vitest';
import { excuseLog, pendingExcuse, reasonCounts } from './excuses';
import type { DayVerdict } from './verdict';

const v = (day: string, status: DayVerdict['status'], reasons: DayVerdict['reasons'] = []): DayVerdict => ({
  day, status, logged: true, deficitOk: true, trained: true, eaten: 0, limit: 1800, burned: 0, kmRun: 0, penaltyKm: reasons.length * 3, reasons,
});

describe('excusas', () => {
  const ledger = {
    '2026-12-01': v('2026-12-01', 'fail', ['noLog', 'noTrain']),
    '2026-12-10': v('2026-12-10', 'ok'),
    '2026-12-12': v('2026-12-12', 'fail', ['over']),
    '2026-12-15': v('2026-12-15', 'fail', ['noTrain']),
  };
  const notes: Record<string, string> = { '2026-12-15': 'Llovía' };
  const rows = excuseLog(ledger, (d) => notes[d], '2026-11-30', '2026-12-17');

  it('sólo fallados, más reciente primero, con su nota', () => {
    expect(rows.map((r) => r.day)).toEqual(['2026-12-15', '2026-12-12', '2026-12-01']);
    expect(rows[0]!.note).toBe('Llovía');
    expect(rows[1]!.note).toBeNull();
  });
  it('pide la excusa del fallo sin nota de la última semana', () => {
    expect(pendingExcuse(rows, '2026-12-17')!.day).toBe('2026-12-12');
    expect(pendingExcuse(rows, '2026-12-30')).toBeNull();
  });
  it('motivos más repetidos', () => {
    expect(reasonCounts(rows)[0]).toEqual({ reason: 'noTrain', n: 2 });
  });
});
