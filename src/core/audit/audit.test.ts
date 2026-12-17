import { describe, expect, it } from 'vitest';
import { auditData, fixable, repair, type AuditInput } from './audit';

const T = '2026-12-17';
const NOW = new Date(2026, 11, 17, 12).getTime();
const clean: AuditInput = {
  profile: { startWeight: 100, targetWeight: 80, startDate: '2026-10-01T08:00:00Z', deadline: '2027-03-01' },
  weights: [{ date: '2026-12-16', kg: 90, ts: 1 }],
  runs: [{ id: 'r1', date: '2026-12-16', startedAt: NOW - 864e5, endedAt: NOW - 864e5 + 1_800_000, durationMs: 1_800_000, distanceM: 5000 }],
  days: { '2026-12-16': { food: [{ id: 'f1', ts: 1, kcal: 500 }], waterMl: 2000, sleepH: 7 } },
  measures: [{ date: '2026-12-01' }],
  strength: [{ id: 's1', date: '2026-12-16', ts: NOW - 864e5, amount: 20 }],
  ledger: { '2026-12-16': {} },
};

describe('auditoría de datos', () => {
  it('datos sanos: sin problemas', () => {
    expect(auditData(clean, T, NOW)).toEqual([]);
  });
  it('detecta futuros e imposibles en cada store', () => {
    const bad: AuditInput = {
      profile: { ...clean.profile!, targetWeight: 120 },
      weights: [...clean.weights, { date: '2026-12-20', kg: 88, ts: 2 }, { date: '2026-12-15', kg: 900, ts: 3 }],
      runs: [...clean.runs, { id: 'r2', date: '2026-12-15', startedAt: NOW - 2 * 864e5, endedAt: NOW - 2 * 864e5 + 60_000, durationMs: 60_000, distanceM: 5000 }],
      days: { ...clean.days, '2026-12-25': { food: [{ id: 'x', ts: 1, kcal: 300 }], waterMl: 0, sleepH: null }, '2026-12-14': { food: [{ id: 'y', ts: 1, kcal: 99_999 }, { id: 'z', ts: 1, kcal: 400 }], waterMl: 50_000, sleepH: 30 } },
      measures: [{ date: '2027-01-01' }],
      strength: [{ id: 's2', date: '2026-12-16', ts: NOW, amount: 0 }],
      ledger: { ...clean.ledger, [T]: {} },
    };
    const xs = auditData(bad, T, NOW);
    expect(xs.map((x) => `${x.store}:${x.ref}${x.sub ? ':' + x.sub : ''}`).sort()).toEqual(
      ['days:2026-12-14:sleep', 'days:2026-12-14:water', 'days:2026-12-14:y', 'days:2026-12-25', 'ledger:2026-12-17', 'measures:2027-01-01', 'profile:meta', 'runs:r2', 'strength:s2', 'weights:2026-12-15', 'weights:2026-12-20'].sort(),
    );
    expect(fixable(xs)).toHaveLength(10);
    const fixed = repair(bad, xs);
    expect(fixed.weights).toEqual(clean.weights);
    expect(fixed.runs).toEqual(clean.runs);
    expect(fixed.days!['2026-12-25']).toBeUndefined();
    expect(fixed.days!['2026-12-14']).toEqual({ food: [{ id: 'z', ts: 1, kcal: 400 }], waterMl: 10_000, sleepH: 16 });
    expect(fixed.measures).toEqual([]);
    expect(fixed.strength).toEqual([]);
    expect(Object.keys(fixed.ledger!)).toEqual(['2026-12-16']);
    // y lo reparado ya no tiene problemas reparables
    expect(fixable(auditData({ ...bad, ...fixed }, T, NOW))).toEqual([]);
  });
});

describe('auditoría: entrenamiento (C2 0.0.50)', () => {
  const T = '2026-12-18';
  const now = Date.parse('2026-12-18T12:00:00');
  const base = { profile: null, weights: [], runs: [], days: {}, measures: [], ledger: {} };
  it('sesiones futuras, eternas o con kcal absurdas; series imposibles; pasos en días futuros', () => {
    const xs = auditData(
      {
        ...base,
        strength: [{ id: 's1', date: T, ts: now, amount: 5000 }],
        workouts: [
          { id: 'w1', date: '2026-12-25', ts: now, totalS: 600, kcal: 90, label: 'Quema 10' },
          { id: 'w2', date: T, ts: now, totalS: 9 * 3600, kcal: 90, label: 'HIIT' },
          { id: 'w3', date: T, ts: now, totalS: 600, kcal: 9000, label: 'HIIT' },
          { id: 'ok', date: T, ts: now, totalS: 600, kcal: 90, label: 'Quema 10' },
        ],
        days: { '2026-12-20': { food: [], waterMl: 0, sleepH: null, steps: 5000 } },
      },
      T,
      now,
    );
    expect(xs.map((x) => `${x.store}:${x.ref}`).sort()).toEqual(['days:2026-12-20', 'strength:s1', 'workouts:w1', 'workouts:w2', 'workouts:w3']);
    const r = repair({ ...base, strength: [], workouts: [{ id: 'w1', date: '2026-12-25', ts: now, totalS: 600, kcal: 90, label: 'x' }, { id: 'ok', date: T, ts: now, totalS: 600, kcal: 90, label: 'x' }] }, xs);
    expect(r.workouts?.map((w) => w.id)).toEqual(['ok']);
  });
});
