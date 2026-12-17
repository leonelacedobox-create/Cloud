import { describe, expect, it } from 'vitest';
import { kcalFromMacros, macroTargets, sumMacros, validateFood } from './macros';
import { FOOD_PRESETS } from './presets';

const empty = { label: '', kcal: null, p: null, c: null, f: null };

describe('macros', () => {
  it('kcal por macros (4/4/9)', () => {
    expect(kcalFromMacros({ p: 10, c: 10, f: 10 })).toBe(170);
    expect(kcalFromMacros({})).toBe(0);
  });
  it('suma con faltantes', () => {
    expect(sumMacros([{ p: 10 }, { c: 5, f: 2 }, {}])).toEqual({ p: 10, c: 5, f: 2 });
  });
  it('objetivos: proteína piso, grasa, carbos = resto', () => {
    const t = macroTargets(90, 1800);
    expect(t.p).toBe(162);
    expect(t.f).toBe(63);
    expect(t.c).toBe(Math.round((1800 - 648 - 567) / 4));
    expect(macroTargets(150, 2500).p).toBe(240); // techo
    expect(macroTargets(90, 900).c).toBe(0); // nunca negativo
  });
  it('valida y calcula kcal desde macros', () => {
    expect(validateFood({ ...empty, kcal: 300 })).toEqual({ ok: true, value: { kcal: 300 } });
    const r = validateFood({ ...empty, label: '  Bife  ', p: 30, f: 10 });
    expect(r).toEqual({ ok: true, value: { kcal: 210, label: 'Bife', p: 30, f: 10 } });
    expect(validateFood(empty).ok).toBe(false);
    expect(validateFood({ ...empty, kcal: 6000 }).ok).toBe(false);
    expect(validateFood({ ...empty, kcal: 100, p: 600 }).ok).toBe(false);
  });
  it('atajos de fábrica coherentes con sus macros (±15 %)', () => {
    for (const f of FOOD_PRESETS) {
      const est = kcalFromMacros(f);
      expect(Math.abs(est - f.kcal) / f.kcal).toBeLessThan(0.15);
    }
  });
});
