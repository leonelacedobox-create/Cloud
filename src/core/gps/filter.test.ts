import { describe, expect, it } from 'vitest';
import { evaluateFix } from './filter';
import { offset } from './geo';

const A = { lat: -34.6, lon: -58.4, t: 0 };
const fix = (northM: number, t: number, acc = 5) => ({ ...offset(A, northM, 0), t, acc, alt: null, speed: null });

describe('filtro GPS', () => {
  it('acepta movimiento normal', () => {
    const v = evaluateFix(A, fix(3, 1000));
    expect(v.accept).toBe(true);
    expect(v.stepM).toBeCloseTo(3, 1);
  });
  it('descarta mala precisión', () => {
    expect(evaluateFix(A, fix(3, 1000, 80))).toMatchObject({ accept: false, reason: 'accuracy' });
    expect(evaluateFix(null, fix(0, 0, 80))).toMatchObject({ accept: false, reason: 'accuracy' });
  });
  it('descarta saltos de antena (velocidad imposible)', () => {
    expect(evaluateFix(A, fix(150, 1000))).toMatchObject({ accept: false, reason: 'speed' });
    // la misma distancia con un hueco de 60 s es legítima
    expect(evaluateFix(A, fix(150, 60_000)).accept).toBe(true);
  });
  it('descarta ruido estando quieto y lecturas viejas', () => {
    expect(evaluateFix(A, fix(1, 1000))).toMatchObject({ accept: false, reason: 'jitter' });
    expect(evaluateFix(A, fix(5, 1000, 25))).toMatchObject({ accept: false, reason: 'jitter' }); // 5 m < 25×0.4
    expect(evaluateFix(A, fix(5, 0))).toMatchObject({ accept: false, reason: 'stale' });
  });
  it('primer punto: acepta si la precisión es buena', () => {
    expect(evaluateFix(null, fix(0, 0))).toEqual({ accept: true, stepM: 0 });
  });
});
