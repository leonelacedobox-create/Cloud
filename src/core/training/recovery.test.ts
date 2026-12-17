import { describe, expect, it } from 'vitest';
import { didTrain, evaluateDay } from '@/core/discipline/verdict';
import { parseDays } from '@/state/days';
import { factsFor, type Sources } from '@/state/ledger';
import { recoveryCredited, recoveryHasQuota, recoveryJustified, recoveryProtocol } from './recovery';
import type { Workout } from './workout';

const wk = (day: string, kind: Workout['kind'], min: number): Workout => ({ id: day + kind, date: day, ts: Date.parse(`${day}T10:00:00`), kind, label: kind, totalS: min * 60, workS: min * 60, kcal: 10 });

describe('día de recuperación', () => {
  it('sólo se habilita si hay algo que recuperar', () => {
    expect(recoveryJustified({ level: 'overload', noRest: false, sleepDebtH: 0 })).toMatchObject({ ok: true, why: 'Sobrecarga de entrenamiento' });
    expect(recoveryJustified({ level: 'ok', noRest: true, sleepDebtH: 0 }).ok).toBe(true);
    expect(recoveryJustified({ level: 'caution', noRest: false, sleepDebtH: 0 }).ok).toBe(true);
    expect(recoveryJustified({ level: 'ok', noRest: false, sleepDebtH: 6 }).why).toMatch(/Deuda de sueño de 6 h/);
    expect(recoveryJustified({ level: 'ok', noRest: false, sleepDebtH: 2 })).toMatchObject({ ok: false });
    expect(recoveryJustified({ level: 'low', noRest: false, sleepDebtH: 0 }).ok).toBe(false);
  });

  it('protocolo: agua y movimiento suave; lo duro se avisa', () => {
    const base = { day: '2026-12-17', waterMl: 2500, waterGoalMl: 2750, steps: 0, workouts: [] as Workout[], kmRun: 0 };
    expect(recoveryProtocol(base)).toEqual({ water: false, move: false, easy: true });
    expect(recoveryProtocol({ ...base, waterMl: 3000, workouts: [wk('2026-12-17', 'activeRest', 10)] })).toEqual({ water: true, move: true, easy: true });
    expect(recoveryProtocol({ ...base, steps: 6000 }).move).toBe(true);
    expect(recoveryProtocol({ ...base, workouts: [wk('2026-12-17', 'hiit', 12)] }).easy).toBe(false);
    expect(recoveryProtocol({ ...base, kmRun: 8 }).easy).toBe(false);
  });

  it('una por semana: el primer día marcado tiene el cupo', () => {
    const marked = new Set(['2026-12-15', '2026-12-17']);
    expect(recoveryHasQuota((d) => marked.has(d), '2026-12-15')).toBe(true);
    expect(recoveryHasQuota((d) => marked.has(d), '2026-12-17')).toBe(false);
    expect(recoveryHasQuota((d) => marked.has(d), '2026-12-21')).toBe(true); // semana nueva
    expect(recoveryCredited({ marked: true, quota: true, protocol: { water: true, move: true, easy: false } })).toBe(true);
    expect(recoveryCredited({ marked: true, quota: false, protocol: { water: true, move: true, easy: true } })).toBe(false);
  });

  it('el veredicto del día: recuperación acreditada salva el entrenamiento', () => {
    const src = (days: Sources['days'], workouts: Workout[] = []): Sources => ({
      profile: { startWeight: 90, targetWeight: 80, startDate: '2026-12-10T08:00:00', deadline: '2027-03-10', createdAt: '', bio: { sex: 'm', birthYear: 1990, heightCm: 180, activity: 'sedentario' } },
      weights: [],
      days,
      runs: [],
      workouts,
    });
    const day = (o: object) => parseDays({ '2026-12-17': { food: [{ id: 'a', ts: 0, kcal: 1200 }], waterMl: 3500, sleepH: 8, checks: {}, ...o } })!;
    const rec = { recovery: { at: Date.parse('2026-12-17T09:00:00'), why: 'Sobrecarga de entrenamiento' } };
    const ok = factsFor('2026-12-17', src(day(rec), [wk('2026-12-17', 'activeRest', 10)]));
    expect(ok.recovery).toBe(true);
    expect(didTrain(ok)).toBe(true);
    expect(evaluateDay(ok).trained).toBe(true);
    // sin movimiento suave no vale
    const noMove = factsFor('2026-12-17', src(day(rec)));
    expect(noMove.recovery).toBeUndefined();
    expect(didTrain(noMove)).toBe(false);
    // sin marcar, tampoco
    expect(factsFor('2026-12-17', src(day({}), [wk('2026-12-17', 'activeRest', 10)])).recovery).toBeUndefined();
  });
});
