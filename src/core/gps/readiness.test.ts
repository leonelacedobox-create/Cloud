import { describe, expect, it } from 'vitest';
import { gpsReadiness, nextStreak, readinessText, READY_ACC_M, READY_STREAK, STALE_S } from './readiness';

describe('gpsReadiness', () => {
  const base = { on: true, acc: 8, ageS: 1, streak: READY_STREAK };
  it('listo sólo con racha, precisión y lectura fresca', () => {
    expect(gpsReadiness(base)).toBe('ready');
    expect(gpsReadiness({ ...base, streak: READY_STREAK - 1 })).toBe('settling');
    expect(gpsReadiness({ ...base, acc: READY_ACC_M + 1 })).toBe('poor');
    expect(gpsReadiness({ ...base, ageS: STALE_S + 1 })).toBe('stale');
    expect(gpsReadiness({ ...base, acc: null, ageS: null })).toBe('none');
    expect(gpsReadiness({ ...base, on: false })).toBe('off');
  });
  it('el límite exacto cuenta como bueno', () => {
    expect(gpsReadiness({ ...base, acc: READY_ACC_M, ageS: STALE_S })).toBe('ready');
  });
  it('racha: suma con lecturas buenas y se corta con una mala', () => {
    expect(nextStreak(2, 5)).toBe(3);
    expect(nextStreak(5, 40)).toBe(0);
  });
  it('textos', () => {
    expect(readinessText('poor', 42.4, 0)).toBe('±42 m · no largues: necesitás ≤20 m');
    expect(readinessText('settling', 0, 1)).toBe('Afinando · 1/3 lecturas buenas');
    expect(readinessText('ready', 5, 9)).toBe('Listo para largar');
  });
});
