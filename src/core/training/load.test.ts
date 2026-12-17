import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { dayLoad, loadSeries, loadStatus, runIntensity } from './load';
import type { Workout } from './workout';

const run = (date: string, km: number, min: number, o: Partial<RunRecord> = {}): RunRecord =>
  ({ id: date + km, date, startedAt: 0, endedAt: 0, durationMs: min * 60_000, distanceM: km * 1000, kcal: 0, avgPaceS: null, maxSpeedMs: 0, splitsMs: [], route: [], source: 'manual', kg: 90, goal: null, targetPaceS: null, intervals: null, ...o }) as RunRecord;
const wk = (date: string, kind: Workout['kind'], min: number): Workout => ({ id: date + kind, date, ts: 0, kind, label: '', totalS: min * 60, workS: 0, kcal: 0 });

describe('carga de entrenamiento', () => {
  it('intensidad de carrera por velocidad', () => {
    expect(runIntensity(run('2026-12-18', 10, 50))).toBe(8); // 5:00/km = 3,33 m/s
    expect(runIntensity(run('2026-12-18', 5, 30))).toBe(7); // 6:00/km
    expect(runIntensity(run('2026-12-18', 3, 30))).toBe(4); // caminata
  });
  it('suma carreras, fuerza y sesiones', () => {
    const s = { runs: [run('2026-12-18', 5, 30)], strength: [{ id: 'a', date: '2026-12-18', ts: 0, ex: 'pushups' as const, amount: 60, kcal: 0 }], workouts: [wk('2026-12-18', 'hiit', 15)] };
    // 30×7 + (60 reps × 2 s = 2 min) × 2 × 5 + 15×8
    expect(dayLoad('2026-12-18', s)).toBe(210 + 20 + 120);
  });
  it('niveles por relación aguda/crónica', () => {
    const steady = Array.from({ length: 28 }, (_, i) => (i % 2 ? 100 : 0)); // 350/semana parejo
    expect(loadStatus(steady).level).toBe('ok');
    const spike = [...Array(21).fill(30), ...Array(7).fill(200)];
    const st = loadStatus(spike);
    expect(st.ratio).toBeGreaterThan(1.5);
    expect(st.level).toBe('overload');
    expect(loadStatus(Array(28).fill(3)).level).toBe('building');
    const drop = [...Array(21).fill(100), ...Array(7).fill(10)];
    expect(loadStatus(drop).level).toBe('low');
  });
  it('días seguidos: hoy sin carga no corta; un día liviano sí', () => {
    const s = [...Array(20).fill(0), 100, 100, 100, 100, 100, 100, 100, 0];
    expect(loadStatus(s)).toMatchObject({ streak: 7, noRest: true });
    const s2 = [...Array(20).fill(0), 100, 100, 30, 100, 100, 100, 100, 100];
    expect(loadStatus(s2)).toMatchObject({ streak: 5, noRest: false });
  });
  it('serie de 28 días termina hoy', () => {
    const s = loadSeries({ runs: [run('2026-12-18', 5, 30)], strength: [], workouts: [] }, '2026-12-18');
    expect(s).toHaveLength(28);
    expect(s.at(-1)).toBe(210);
  });
});
