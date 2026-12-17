import { describe, expect, it } from 'vitest';
import { daysLeftInWeek, hash, progressOf, weekChallenges, type WeekStats } from './challenges';

const H = { avgWeeklyKm: 20, longestRunKm: 7.4 };
const S: WeekStats = { km: 12, deficitDays: 5, waterDays: 2, pushups: 320, weighins: 3, longestRunKm: 8.2, strengthDays: 1, cleanDays: 0 };

describe('challenges', () => {
  it('determinístico por semana: km + 2 distintos', () => {
    const a = weekChallenges('2026-12-14', H);
    expect(weekChallenges('2026-12-14', H)).toEqual(a);
    expect(a).toHaveLength(3);
    expect(a[0]!.kind).toBe('km');
    expect(a[0]!.target).toBe(23);
    expect(new Set(a.map((c) => c.kind)).size).toBe(3);
  });
  it('varía entre semanas', () => {
    const sets = new Set(['2026-11-02', '2026-11-09', '2026-11-16', '2026-11-23', '2026-11-30'].map((w) => weekChallenges(w, H).map((c) => c.kind).join()));
    expect(sets.size).toBeGreaterThan(1);
  });
  it('objetivos escalan con el historial', () => {
    const low = weekChallenges('2026-12-14', { avgWeeklyKm: 0, longestRunKm: 0 });
    expect(low[0]!.target).toBe(10);
    for (const w of ['2026-11-02', '2026-11-09', '2026-11-16', '2026-11-23', '2026-11-30', '2026-12-07']) {
      const lr = weekChallenges(w, H).find((c) => c.kind === 'longRun');
      if (lr) expect(lr.target).toBe(9);
    }
  });
  it('progreso', () => {
    const p = progressOf(
      [
        { kind: 'km', target: 23, title: '', unit: 'km' },
        { kind: 'pushups', target: 300, title: '', unit: 'reps' },
        { kind: 'longRun', target: 9, title: '', unit: 'km' },
      ],
      S,
    );
    expect(p.map((x) => [x.value, x.done])).toEqual([
      [12, false],
      [320, true],
      [8.2, false],
    ]);
    expect(p[1]!.frac).toBe(1);
  });
  it('hash estable y días restantes', () => {
    expect(hash('abc')).toBe(hash('abc'));
    expect(daysLeftInWeek('2026-12-14', '2026-12-14')).toBe(7);
    expect(daysLeftInWeek('2026-12-14', '2026-12-20')).toBe(1);
  });
});
