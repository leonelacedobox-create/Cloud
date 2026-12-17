import { describe, expect, it } from 'vitest';
import { goalDistance, STALE_WEIGH_DAYS, type DistanceInput } from './distance';

const base: DistanceInput = { startKg: 96, currentKg: 90, targetKg: 84, today: '2026-12-17', deadline: '2027-02-15', weekAgoKg: 90.8, lastWeighDay: '2026-12-17', step: 2 };

describe('distancia al objetivo', () => {
  it('kg que faltan, recorrido y su costo', () => {
    const d = goalDistance(base);
    expect(d).toMatchObject({ leftKg: 6, lostKg: 6, totalKg: 12, pct: 0.5, done: false, gained: false, kcal: 46200, daysLeft: 60, gPerDay: 100, weekKg: -0.8, weeksAtPace: 8, staleDays: null });
    // 46.200 kcal a ~93 kcal por km (90 kg): 495 km de carrera, 99 salidas de 5 km
    expect(d.km).toBe(495);
    expect(d.runs5k).toBe(99);
  });

  it('hitos cada N kg entre inicio y meta (sin la meta), marcados si ya se cruzaron', () => {
    const d = goalDistance(base);
    expect(d.ticks.map((t) => [t.kg, Math.round(t.pos * 100), t.passed])).toEqual([
      [94, 17, true],
      [92, 33, true],
      [90, 50, true],
      [88, 67, false],
      [86, 83, false],
    ]);
    expect(goalDistance({ ...base, step: 3 }).ticks.map((t) => t.kg)).toEqual([93, 90, 87]);
  });

  it('ritmo de la semana: estancado o subiendo no da semanas; sin pesaje viejo, sin ritmo', () => {
    expect(goalDistance({ ...base, weekAgoKg: 90 }).weeksAtPace).toBeNull();
    expect(goalDistance({ ...base, weekAgoKg: 89.5 })).toMatchObject({ weekKg: 0.5, weeksAtPace: null });
    expect(goalDistance({ ...base, weekAgoKg: null })).toMatchObject({ weekKg: null, weeksAtPace: null });
  });

  it('por encima del inicio: recorrido en 0 y marca de subida', () => {
    const d = goalDistance({ ...base, currentKg: 97 });
    expect(d).toMatchObject({ leftKg: 13, lostKg: -1, pct: 0, gained: true });
    expect(d.pos).toBeLessThan(0);
  });

  it('meta alcanzada, plazo vencido y pesaje viejo', () => {
    expect(goalDistance({ ...base, currentKg: 83.6 })).toMatchObject({ done: true, leftKg: 0, pct: 1, gPerDay: null, weeksAtPace: null });
    expect(goalDistance({ ...base, deadline: '2026-12-10' })).toMatchObject({ daysLeft: 0, gPerDay: null });
    expect(goalDistance({ ...base, lastWeighDay: '2026-12-12' }).staleDays).toBe(5);
    expect(goalDistance({ ...base, lastWeighDay: '2026-12-15' }).staleDays).toBeNull();
    expect(STALE_WEIGH_DAYS).toBe(4);
    expect(goalDistance({ ...base, lastWeighDay: null }).staleDays).toBeNull();
  });
});
