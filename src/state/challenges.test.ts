import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { challengesFor, historyBefore, weekStats } from './challenges';
import { closeLedger, type Sources } from './ledger';

const run = (date: string, km: number) => ({ id: date + km, date, distanceM: km * 1000, kcal: km * 90, durationMs: km * 330_000 }) as RunRecord;
const day = (kcal: number, waterMl: number, sleepH: number | null) => ({ food: [{ id: 'f', ts: 0, kcal }], waterMl, sleepH, checks: {} });

const src: Sources = {
  profile: {
    startWeight: 90,
    targetWeight: 80,
    startDate: '2026-11-01T08:00:00',
    deadline: '2027-03-10',
    createdAt: '',
    bio: { sex: 'm', birthYear: 1990, heightCm: 180, activity: 'sedentario' },
  },
  weights: [
    { date: '2026-12-14', kg: 89, ts: 0 },
    { date: '2026-12-16', kg: 88.6, ts: 0 },
  ],
  days: {
    '2026-12-14': day(1300, 3250, 7.5), // limpio: déficit + agua + sueño + carrera
    '2026-12-15': day(1300, 1000, 8), // déficit, sin agua
    '2026-12-16': day(3500, 3500, 7), // excedido
  },
  runs: [run('2026-12-14', 6), run('2026-12-16', 3.5), run('2026-12-03', 10), run('2026-11-20', 4)],
  strength: [
    { id: 's1', date: '2026-12-15', ts: 0, ex: 'pushups', amount: 120, kcal: 40 },
    { id: 's2', date: '2026-12-16', ts: 0, ex: 'pushups', amount: 30, kcal: 10 },
  ],
};

describe('desafíos: estadísticas semanales', () => {
  const today = '2026-12-17';
  const ledger = closeLedger(src, {}, today);
  it('cuenta km, días, flexiones, pesajes y días limpios', () => {
    const s = weekStats('2026-12-14', today, src, ledger, today);
    expect(s).toMatchObject({ km: 9.5, longestRunKm: 6, deficitDays: 2, waterDays: 2, pushups: 150, weighins: 2, strengthDays: 1, cleanDays: 1 });
  });
  it('historial de 4 semanas previas', () => {
    expect(historyBefore('2026-12-14', src)).toEqual({ avgWeeklyKm: 3.5, longestRunKm: 10 });
  });
  it('semana actual y anterior', () => {
    const w = challengesFor(today, src, ledger, '2026-11-01');
    expect(w.weekStart).toBe('2026-12-14');
    expect(w.current).toHaveLength(3);
    expect(w.previous).toHaveLength(3);
    expect(challengesFor(today, src, ledger, '2026-12-15').previous).toBeNull();
  });
});
