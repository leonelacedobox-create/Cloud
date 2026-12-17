import { describe, expect, it } from 'vitest';
import { kcalPlan, walkAlternative } from './kcalPace';

describe('calculadora de ritmo para meta calórica', () => {
  it('ritmo necesario', () => {
    const p = kcalPlan(500, 80, 40)!; // 6,03 km en 40 min
    expect(p.mode).toBe('run');
    if (p.mode === 'run') {
      expect(p.km).toBeCloseTo(6.03, 2);
      expect(Math.round(p.paceS)).toBe(398);
    }
  });
  it('imposible: pide menos de 3:00/km', () => {
    const p = kcalPlan(1000, 80, 30)!;
    expect(p.mode).toBe('impossible');
    if (p.mode === 'impossible') expect(p.minMinutes).toBe(37);
  });
  it('sobra tiempo: trote suave', () => {
    const p = kcalPlan(200, 80, 60)!;
    expect(p.mode).toBe('easy');
    if (p.mode === 'easy') {
      expect(p.paceS).toBe(500);
      expect(p.minutes).toBe(21);
    }
  });
  it('datos inválidos y caminata', () => {
    expect(kcalPlan(0, 80, 30)).toBeNull();
    expect(kcalPlan(300, 80, 0)).toBeNull();
    expect(walkAlternative(300, 80)!.km).toBeCloseTo(6.25, 2);
    expect(walkAlternative(300, 80)!.minutes).toBe(63);
  });
});
