import { describe, expect, it } from 'vitest';
import { bmi, bmiCategory, bmr, dailyBudget, isBio } from './metabolism';

describe('metabolismo', () => {
  it('IMC y categoría', () => {
    expect(bmi(90, 180)).toBeCloseTo(27.78, 2);
    expect(bmiCategory(27.78).label).toBe('Sobrepeso');
    expect(bmiCategory(17).tone).toBe('alert');
  });
  it('TMB Mifflin-St Jeor', () => {
    expect(bmr(90, 180, 30, 'm')).toBe(900 + 1125 - 150 + 5);
    expect(bmr(70, 165, 40, 'f')).toBe(700 + 1031.25 - 200 - 161);
  });
  it('límite diario = mantenimiento − déficit, con piso y faltante a entrenar', () => {
    const bio = { sex: 'm', birthYear: 1996, heightCm: 180, activity: 'sedentario' } as const;
    const now = new Date('2026-06-01');
    const b = dailyBudget(90, bio, 500, now);
    expect(b.tdee).toBeCloseTo(1880 * 1.2);
    expect(b.dailyLimit).toBeCloseTo(1880 * 1.2 - 500);
    expect(b.exerciseShortfall).toBe(0);
    const hard = dailyBudget(90, bio, 1200, now);
    expect(hard.dailyLimit).toBe(1500);
    expect(hard.exerciseShortfall).toBeCloseTo(1500 - (2256 - 1200));
  });
  it('valida biometría', () => {
    expect(isBio({ sex: 'f', birthYear: 1990, heightCm: 165, activity: 'ligero' })).toBe(true);
    expect(isBio({ sex: 'x', birthYear: 1990, heightCm: 165, activity: 'ligero' })).toBe(false);
    expect(isBio({ sex: 'm', birthYear: 1990, heightCm: 50, activity: 'ligero' })).toBe(false);
  });
});
