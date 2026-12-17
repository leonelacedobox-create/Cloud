import { describe, expect, it } from 'vitest';
import { debrief } from './debrief';

const day = (d: number) => new Date(2026, 11, d, 8).getTime();
const run = (id: string, d: number, km: number, pace: number | null, extra = {}) => ({
  id,
  startedAt: day(d),
  distanceM: km * 1000,
  durationMs: pace ? km * pace * 1000 : 0,
  kcal: km * 80,
  avgPaceS: pace,
  source: 'gps' as const,
  intervals: null,
  ...extra,
});

describe('informe post-carrera', () => {
  const hist = [run('a', 1, 3, 330), run('b', 5, 5, 320), run('c', 8, 4, 340), run('i', 9, 2, 300, { intervals: {} })];
  it('contra la anterior (sin contar intervalos)', () => {
    const d = debrief(run('x', 10, 6, 315), hist);
    expect(d.prev!.date).toBe(day(8));
    expect(d.prev!.distance).toEqual({ diff: 2000, better: true });
    expect(d.prev!.pace).toEqual({ diff: -25, better: true });
    expect(d.prev!.kcal.better).toBe(true);
  });
  it('puesto en el mes y ritmo contra el historial', () => {
    const d = debrief(run('x', 10, 4.5, 335), hist);
    expect(d.monthRank).toEqual({ pos: 2, of: 5 });
    expect(d.paceBeatPct).toBe(25); // sólo supera a c (340) de 4 con ≥1 km
    expect(d.fatG).toBe(Math.round((4.5 * 80) / 7.7));
  });
  it('primera carrera: sin anterior ni porcentaje', () => {
    const d = debrief(run('x', 10, 2, 330), []);
    expect(d.prev).toBeNull();
    expect(d.monthRank).toEqual({ pos: 1, of: 1 });
    expect(d.paceBeatPct).toBeNull();
  });
});
