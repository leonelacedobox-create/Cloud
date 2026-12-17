import { describe, expect, it } from 'vitest';
import { intervalPhase, intervalTotalMs, isIntervalCfg } from './intervals';

const c = { workS: 60, restS: 30, rounds: 3 };

describe('intervalos', () => {
  it('fases por tiempo activo', () => {
    expect(intervalPhase(c, 0)).toEqual({ phase: 'work', round: 1, remainingMs: 60_000, phaseMs: 60_000 });
    expect(intervalPhase(c, 70_000)).toMatchObject({ phase: 'rest', round: 1, remainingMs: 20_000 });
    expect(intervalPhase(c, 95_000)).toMatchObject({ phase: 'work', round: 2, remainingMs: 55_000 });
  });
  it('sin descanso final y fin', () => {
    expect(intervalTotalMs(c)).toBe(240_000);
    expect(intervalPhase(c, 239_000)).toMatchObject({ phase: 'work', round: 3 });
    expect(intervalPhase(c, 240_000).phase).toBe('done');
  });
  it('valida', () => {
    expect(isIntervalCfg(c)).toBe(true);
    expect(isIntervalCfg({ workS: 1, restS: 0, rounds: 1 })).toBe(false);
  });
});
