import { describe, expect, it } from 'vitest';
import { calorieDebt, DEFAULT_PACE_S, fmtPace, usualPace } from './calorieDebt';

const run = (km: number, min: number, t: number) => ({ distanceM: km * 1000, durationMs: min * 60_000, startedAt: t });

describe('calorieDebt', () => {
  it('sin exceso no hay deuda', () => {
    expect(calorieDebt(0, 90, 360)).toMatchObject({ km: 0, minutes: 0 });
    expect(calorieDebt(-200, 90, 360).km).toBe(0);
  });
  it('kcal → km redondeados hacia arriba y minutos a tu ritmo', () => {
    // 300 kcal / (90 × 1,036) = 3,217 → 3,3 km; a 6:00 → 19,8 → 20 min
    expect(calorieDebt(300, 90, 360)).toEqual({ kcal: 300, km: 3.3, minutes: 20, paceS: 360, ownPace: true });
  });
  it('sin carreras usa el ritmo por defecto', () => {
    const d = calorieDebt(500, 100, null);
    expect(d.paceS).toBe(DEFAULT_PACE_S);
    expect(d.ownPace).toBe(false);
  });
  it('peso inválido no rompe', () => {
    expect(calorieDebt(300, 0, 360).km).toBe(0);
  });
});

describe('usualPace', () => {
  it('promedia las últimas carreras de ≥1 km por distancia', () => {
    expect(usualPace([run(5, 30, 3), run(5, 35, 2), run(0.5, 2, 4)])).toBe(390);
  });
  it('sólo las últimas N', () => {
    expect(usualPace([run(5, 30, 10), run(5, 60, 1)], 1)).toBe(360);
  });
  it('descarta ritmos absurdos y vacío', () => {
    expect(usualPace([])).toBeNull();
    expect(usualPace([run(2, 60, 1)])).toBeNull();
  });
  it('formato de ritmo', () => {
    expect(fmtPace(395)).toBe('6:35');
    expect(fmtPace(359.6)).toBe('6:00');
  });
});
