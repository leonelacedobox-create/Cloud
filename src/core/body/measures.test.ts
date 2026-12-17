import { describe, expect, it } from 'vitest';
import { latestMeasure, measureLines, parseMeasures, upsertMeasures, validateCm } from './measures';

describe('medidas', () => {
  it('parse descarta basura y valores imposibles', () => {
    const r = parseMeasures([{ date: '2026-12-01', ts: 1, waist: 100, chest: 999 }, { date: 'x', ts: 2, waist: 90 }, { date: '2026-12-02', ts: 3 }, null]);
    expect(r).toEqual([{ date: '2026-12-01', ts: 1, waist: 100 }]);
    expect(parseMeasures('no')).toBeNull();
  });
  it('upsert por día conserva lo que no se cargó', () => {
    let l = upsertMeasures([], '2026-12-01', { waist: 100.04, chest: 110 }, 1);
    l = upsertMeasures(l, '2026-12-01', { waist: 99.5 }, 2);
    expect(l).toEqual([{ date: '2026-12-01', ts: 2, waist: 99.5, chest: 110 }]);
    expect(upsertMeasures(l, '2026-12-02', { hip: 5 }, 3)).toEqual(l);
  });
  it('resumen: última, contra la anterior y contra la primera', () => {
    let l = upsertMeasures([], '2026-11-01', { waist: 104, thigh: 66 }, 1);
    l = upsertMeasures(l, '2026-11-15', { waist: 101.5 }, 2);
    l = upsertMeasures(l, '2026-12-01', { waist: 99, chest: 112 }, 3);
    const w = measureLines(l).find((x) => x.key === 'waist')!;
    expect(w).toMatchObject({ current: 99, delta: -2.5, total: -5, n: 3, date: '2026-12-01' });
    const t = measureLines(l).find((x) => x.key === 'thigh')!;
    expect(t).toMatchObject({ current: 66, delta: null, total: null, n: 1 });
    expect(measureLines(l).find((x) => x.key === 'hip')!.current).toBeNull();
    expect(latestMeasure(l, 'thigh')).toBe(66);
  });
  it('validación', () => {
    expect(validateCm(null)).toBeNull();
    expect(validateCm(95)).toBeNull();
    expect(validateCm(5)).toMatch(/Entre/);
  });
});
