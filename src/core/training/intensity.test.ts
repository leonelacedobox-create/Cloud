import { describe, expect, it } from 'vitest';
import { DEFAULT_SET_PLAN } from '@/core/strength/sets';
import { mergeDay } from '@/core/backup/merge';
import { intensityPlan, intensityWarning, scaleKm, suggestIntensity } from './intensity';
import { planStatus } from './weekPlan';

const none = { km: 0, strength: false, hiitMin: 0, activeRest: false };

describe('intensidad del día', () => {
  it('escala km y series', () => {
    expect(scaleKm(9, 'soft')).toBe(6.5); // 6.3 → 6.5
    expect(scaleKm(9, 'assault')).toBe(11.5); // 11.25 → 11.5
    expect(scaleKm(1, 'soft')).toBe(1);
    expect(intensityPlan(DEFAULT_SET_PLAN, 'soft').pushups).toEqual({ sets: 3, reps: 15 });
    expect(intensityPlan(DEFAULT_SET_PLAN, 'assault').plank).toEqual({ sets: 4, reps: 60 });
    expect(intensityPlan(DEFAULT_SET_PLAN, 'standard')).toBe(DEFAULT_SET_PLAN);
    expect(intensityPlan({ ...DEFAULT_SET_PLAN, pushups: { sets: 1, reps: 10 } }, 'soft').pushups.sets).toBe(1);
  });

  it('sugerencia según carga y sueño', () => {
    expect(suggestIntensity({ level: 'overload', noRest: false, sleepH: 8 }).i).toBe('soft');
    expect(suggestIntensity({ level: 'ok', noRest: true, sleepH: 8 }).i).toBe('soft');
    expect(suggestIntensity({ level: 'ok', noRest: false, sleepH: 5 }).why).toMatch(/5:00 h/);
    expect(suggestIntensity({ level: 'low', noRest: false, sleepH: null }).i).toBe('assault');
    expect(suggestIntensity({ level: 'ok', noRest: false, sleepH: 7 }).i).toBe('standard');
    expect(intensityWarning('assault', { level: 'overload', noRest: false, sleepH: 8 })).toMatch(/lesiones/);
    expect(intensityWarning('soft', { level: 'overload', noRest: false, sleepH: 8 })).toBeNull();
    expect(intensityWarning('assault', { level: 'ok', noRest: false, sleepH: 8 })).toBeNull();
  });

  it('el plan del día se juzga con los km escalados', () => {
    const run = { day: '2026-12-15', kind: 'run' as const, km: 10 };
    expect(planStatus(run, { ...none, km: 6 }, '2026-12-17')).toBe('partial');
    expect(planStatus(run, { ...none, km: 6 }, '2026-12-17', run.day, 0.7)).toBe('done'); // 6 ≥ 7 × 0,8
    expect(planStatus(run, { ...none, km: 9 }, '2026-12-17', run.day, 1.25)).toBe('partial'); // 9 < 12,5 × 0,8
  });

  it('el respaldo conserva la intensidad', () => {
    const d: { food: never[]; waterMl: number; sleepH: null; checks: Record<string, boolean>; intensity?: string } = { food: [], waterMl: 0, sleepH: null, checks: {} };
    expect(mergeDay({ ...d }, { ...d, intensity: 'assault' }).intensity).toBe('assault');
    expect(mergeDay({ ...d, intensity: 'soft' }, { ...d, intensity: 'assault' }).intensity).toBe('soft');
  });
});
