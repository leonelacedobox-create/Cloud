import { describe, expect, it } from 'vitest';
import { statusSummary } from './statusCard';

describe('statusSummary', () => {
  const w = [
    { date: '2026-12-01', kg: 92 },
    { date: '2026-12-08', kg: 91 },
    { date: '2026-12-15', kg: 90.3 },
  ];
  it('peso, falta, % hecho, exigido y real', () => {
    const s = statusSummary(w, 100, 80, 90.3, 97);
    expect(s).toMatchObject({ lastDelta: -0.7, leftKg: 10.3, donePct: 49, requiredKgWeek: 0.74, actualKgWeek: 0.7, aggressive: false });
  });
  it('vencido con kg pendientes: exigido infinito y agresivo', () => {
    const s = statusSummary(w, 100, 80, 90.3, 0);
    expect(s.requiredKgWeek).toBe(Infinity);
    expect(s.aggressive).toBe(true);
  });
  it('meta cumplida', () => {
    expect(statusSummary([{ date: '2026-12-01', kg: 79 }], 100, 80, 79, 10)).toMatchObject({ leftKg: 0, donePct: 100, requiredKgWeek: 0, lastDelta: null, actualKgWeek: null });
  });
});
