import { describe, expect, it } from 'vitest';
import { buildManualRecord, validateManual } from './manual';

describe('registro manual', () => {
  it('valida ritmos plausibles', () => {
    expect(validateManual({ distanceKm: 5, durationMs: 1_500_000 })).toBeNull();
    expect(validateManual({ distanceKm: 10, durationMs: 1_200_000 })).toMatch(/imposible/);
    expect(validateManual({ distanceKm: 0, durationMs: 1 })).toMatch(/Distancia/);
  });
  it('construye registro con kcal y parciales estimados', () => {
    const r = buildManualRecord({ date: '2026-12-16', distanceKm: 5.5, durationMs: 1_650_000, kind: 'cinta' }, 90, 'm1', new Date('2026-12-17T12:00:00').getTime());
    expect(r.source).toBe('manual');
    expect(r.kcal).toBeCloseTo(90 * 5.5 * 1.036);
    expect(r.splitsMs).toEqual([300_000, 300_000, 300_000, 300_000, 300_000]);
    expect(r.best5kMs).toBe(1_500_000);
    expect(r.note).toBe('Cinta');
    expect(new Date(r.endedAt).getDate()).toBe(16);
  });
});
