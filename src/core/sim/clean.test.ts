import { describe, expect, it } from 'vitest';
import { auditData, repair, type AuditInput } from '@/core/audit/audit';
import { simIssues, simSummary } from './clean';

const base = (): AuditInput => ({
  profile: null,
  weights: [{ date: '2026-12-10', kg: 90, ts: 1 }],
  runs: [
    { id: 'r1', date: '2026-12-10', startedAt: 1, endedAt: 2_000_000, durationMs: 1_800_000, distanceM: 5000 },
    { id: 'sim-r4', date: '2026-12-11', startedAt: 1, endedAt: 2_000_000, durationMs: 1_800_000, distanceM: 5000 },
  ],
  days: {
    '2026-12-10': { food: [{ id: 'a', ts: 1, kcal: 500, label: 'Pollo' }, { id: 'sim-f3-1', ts: 2, kcal: 300, label: 'Avena con banana' }], waterMl: 2000, sleepH: 7 },
    '2026-12-11': { food: [{ id: 'sim-j3', ts: 3, kcal: 870, label: 'Pizza' }], waterMl: 0, sleepH: null },
  },
  measures: [],
  strength: [{ id: 'sim-s2-0', date: '2026-12-10', ts: 1, amount: 20 }, { id: 's9', date: '2026-12-10', ts: 1, amount: 20 }],
  workouts: [{ id: 'sim-w2', date: '2026-12-10', ts: 1, totalS: 280, kcal: 45, label: 'Tabata' }],
  caffeine: [{ id: 'sim-c1-0', date: '2026-12-10', ts: 1, mg: 95 }],
  pains: [],
  gallery: [],
  ledger: {},
});

describe('datos de prueba mezclados (C2 0.0.86)', () => {
  it('se reconocen por el id, con qué y de cuándo', () => {
    const xs = simIssues(base());
    expect(xs.map((x) => [x.store, x.ref, x.sub ?? null])).toEqual([
      ['runs', 'sim-r4', null],
      ['strength', 'sim-s2-0', null],
      ['workouts', 'sim-w2', null],
      ['caffeine', 'sim-c1-0', null],
      ['days', '2026-12-10', 'sim-f3-1'],
      ['days', '2026-12-11', 'sim-j3'],
    ]);
    expect(xs.every((x) => x.kind === 'sim' && x.fix === 'remove')).toBe(true);
    expect(xs[0]!.problem).toBe('Dato de prueba de la simulación: carrera del 11/12');
    expect(simSummary(xs)).toBe('1 carrera · 2 comidas · 1 serie de fuerza · 1 sesión · 1 dosis de cafeína');
  });
  it('la auditoría los marca fuera de simulación y los ignora adentro', () => {
    const i = base();
    expect(auditData(i, '2026-12-17', Date.parse('2026-12-17T12:00:00Z')).filter((x) => x.kind === 'sim')).toHaveLength(6);
    expect(auditData(i, '2026-12-17', Date.parse('2026-12-17T12:00:00Z'), { sim: true }).filter((x) => x.kind === 'sim')).toHaveLength(0);
  });
  it('limpiar quita solo lo de prueba: lo real queda intacto', () => {
    const i = base();
    const r = repair(i, simIssues(i));
    expect(r.runs!.map((x) => x.id)).toEqual(['r1']);
    expect(r.strength!.map((x) => x.id)).toEqual(['s9']);
    expect(r.workouts).toEqual([]);
    expect(r.caffeine).toEqual([]);
    expect(r.days!['2026-12-10']!.food.map((f) => f.id)).toEqual(['a']);
    expect(r.days!['2026-12-10']!.waterMl).toBe(2000);
    expect(r.days!['2026-12-11']!.food).toEqual([]);
    expect(r.weights).toBeUndefined();
  });
});
