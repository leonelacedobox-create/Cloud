import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { newPatches, PATCHES, patches, type PatchInput } from './patches';

const base = (o: Partial<PatchInput> = {}): PatchInput => ({
  today: '2026-03-01',
  startKg: 100,
  targetKg: 90,
  weights: [],
  runs: [],
  ledger: {},
  strength: [],
  tests: [],
  photos: [],
  hourOf: (ts) => new Date(ts).getUTCHours(),
  ...o,
});
const get = (l: ReturnType<typeof patches>, id: string) => l.find((p) => p.def.id === id)!;

describe('parches tácticos', () => {
  it('todos los parches tienen estado y ids únicos', () => {
    const l = patches(base());
    expect(l).toHaveLength(PATCHES.length);
    expect(new Set(PATCHES.map((p) => p.id)).size).toBe(PATCHES.length);
    expect(l.every((p) => p.earned === null)).toBe(true);
  });

  it('peso: fecha del primer pesaje que cruza cada umbral', () => {
    const l = patches(
      base({
        weights: [
          { date: '2026-01-05', kg: 99.5 },
          { date: '2026-01-10', kg: 98.9 },
          { date: '2026-02-01', kg: 94.8 },
        ],
      }),
    );
    expect(get(l, 'kg1').earned).toBe('2026-01-10');
    expect(get(l, 'kg5').earned).toBe('2026-02-01');
    expect(get(l, 'half').earned).toBe('2026-02-01');
    expect(get(l, 'kg10').earned).toBeNull();
    expect(get(l, 'kg10').left).toBe('Faltan 4,8 kg');
    expect(get(l, 'goal').progress).toBeCloseTo(0.52, 2);
  });

  it('carrera: distancia, acumulado, ritmo y madrugadas', () => {
    const r = (date: string, km: number, hour = 9, pace: number | null = 400) => ({ date, distanceM: km * 1000, startedAt: Date.parse(`${date}T${String(hour).padStart(2, '0')}:00:00Z`), avgPaceS: pace });
    const runs = [r('2026-01-02', 3, 6), r('2026-01-04', 5.2, 6, 350), r('2026-01-06', 6, 6), r('2026-01-08', 4, 6), r('2026-01-10', 10.5, 6)];
    const l = patches(base({ runs }));
    expect(get(l, 'run5').earned).toBe('2026-01-04');
    expect(get(l, 'run10').earned).toBe('2026-01-10');
    expect(get(l, 'run21').earned).toBeNull();
    expect(get(l, 'pace6').earned).toBe('2026-01-04');
    expect(get(l, 'dawn').earned).toBe('2026-01-10');
    expect(get(l, 'km100').left).toBe('Faltan 72 km');
  });

  it('disciplina: racha con días sin datos que no cortan y total de días', () => {
    const ledger: Record<string, { status: 'ok' | 'fail' | 'void' }> = {};
    for (let i = 0; i < 10; i++) ledger[addDays('2026-01-01', i)] = { status: i === 3 ? 'void' : i === 8 ? 'fail' : 'ok' };
    const l = patches(base({ ledger }));
    // ok 0,1,2,(void 3),4,5,6,7 → la 7.ª ok llega el 01-08
    expect(get(l, 'streak7').earned).toBe('2026-01-08');
    expect(get(l, 'streak30').left).toBe('Mejor racha: 7 de 30');
    expect(get(l, 'ok100').left).toBe('8 de 100 días');
  });

  it('fuerza y registro', () => {
    const l = patches(
      base({
        strength: [
          { date: '2026-01-01', ex: 'pushups', amount: 60 },
          { date: '2026-01-01', ex: 'pushups', amount: 45 },
          { date: '2026-01-02', ex: 'plank', amount: 150 },
        ],
        tests: ['2026-02-02', '2026-01-20'],
        photos: ['2026-01-01', '2026-01-08'],
      }),
    );
    expect(get(l, 'push100').earned).toBe('2026-01-01');
    expect(get(l, 'plank3').left).toBe('Tu máximo: 150 s');
    expect(get(l, 'test').earned).toBe('2026-01-20');
    expect(get(l, 'photos8').left).toBe('2 de 8 fotos');
  });

  it('anuncia solo los nuevos', () => {
    const l = patches(base({ weights: [{ date: '2026-01-05', kg: 98 }] }));
    expect(newPatches(l, []).map((p) => p.def.id)).toEqual(['kg1']);
    expect(newPatches(l, ['kg1'])).toEqual([]);
  });
});
