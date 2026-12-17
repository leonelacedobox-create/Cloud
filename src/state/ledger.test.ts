import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { closeLedger, factsFor, type Sources } from './ledger';

const src = (over: Partial<Sources> = {}): Sources => ({
  profile: {
    startWeight: 90,
    targetWeight: 80,
    startDate: '2026-12-10T08:00:00',
    deadline: '2027-03-10',
    createdAt: '',
    bio: { sex: 'm', birthYear: 1990, heightCm: 180, activity: 'sedentario' },
  },
  weights: [],
  days: {},
  runs: [],
  ...over,
});

describe('libro de días', () => {
  it('hechos del día con límite calculado', () => {
    const f = factsFor('2026-12-10', src({ days: { '2026-12-10': { food: [{ id: 'a', ts: 0, kcal: 1200 }], waterMl: 0, sleepH: null, checks: {} } } }));
    expect(f.eaten).toBe(1200);
    expect(f.limit).toBeGreaterThan(1400);
    expect(f.bodyKg).toBe(90);
  });

  it('cierra desde el inicio hasta ayer', () => {
    const run = { id: 'r', date: '2026-12-11', distanceM: 5000, kcal: 450, durationMs: 1_800_000 } as RunRecord;
    const l = closeLedger(
      src({ runs: [run], days: { '2026-12-11': { food: [{ id: 'a', ts: 0, kcal: 1500 }], waterMl: 0, sleepH: null, checks: {} } } }),
      {},
      '2026-12-13',
    );
    expect(Object.keys(l)).toEqual(['2026-12-10', '2026-12-11', '2026-12-12']);
    expect(l['2026-12-10']!.reasons).toEqual(['noLog', 'noTrain']);
    expect(l['2026-12-11']!.status).toBe('ok');
  });

  it('no re-evalúa días viejos ya cerrados', () => {
    const frozen = { day: '2026-12-10', status: 'ok' } as never;
    const l = closeLedger(src(), { '2026-12-10': frozen }, '2026-12-30');
    expect(l['2026-12-10']).toBe(frozen); // >7 días: congelado
    expect(l['2026-12-29']!.status).toBe('fail'); // reciente: evaluado
  });
});

describe('ajuste automático del límite', () => {
  const food = (kcal: number) => ({ food: [{ id: 'x', ts: 0, kcal }], waterMl: 0, sleepH: null, checks: {} });
  it('el exceso de la última semana recorta el límite, sólo desde que rige', async () => {
    const { limitFor } = await import('./ledger');
    const plain = limitFor('2026-12-14', src())!;
    const days = { '2026-12-12': food(plain.base + 700) };
    expect(limitFor('2026-12-14', src({ days }))!.adjust).toBe(0); // apagado
    const on = limitFor('2026-12-14', src({ days, adjustFrom: '2026-12-13' }))!;
    expect(on.adjust).toBe(100);
    expect(on.limit).toBe(Math.max(on.floor, on.base - 100));
    expect(limitFor('2026-12-12', src({ days, adjustFrom: '2026-12-13' }))!.adjust).toBe(0); // no para atrás
  });
  it('escudo y piso en el mismo desglose', async () => {
    const { limitFor } = await import('./ledger');
    const sat = limitFor('2026-12-19', src({ shieldFrom: '2026-12-10' }))!;
    expect(sat.shield).toBeGreaterThan(0);
    expect(sat.limit).toBeGreaterThanOrEqual(sat.floor);
  });
});
