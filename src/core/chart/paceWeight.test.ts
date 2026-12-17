import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { paceWeight } from './paceWeight';
import { linearFit } from './regression';

let n = 0;
const run = (kg: number, paceS: number, km = 5, d = 1): RunRecord => ({
  id: 'r' + n++,
  date: `2026-03-${String(d).padStart(2, '0')}`,
  startedAt: 0,
  endedAt: 0,
  durationMs: 0,
  distanceM: km * 1000,
  kcal: 0,
  avgPaceS: paceS,
  maxSpeedMs: 0,
  splitsMs: [],
  best1kMs: null,
  best5kMs: null,
  route: [],
  source: 'manual',
  kg,
  goal: null,
  targetPaceS: null,
  intervals: null,
});

describe('regresión lineal', () => {
  it('recta exacta → r = 1', () => {
    const f = linearFit([1, 2, 3, 4].map((x) => ({ x, y: 10 + 2 * x })))!;
    expect(f.a).toBeCloseTo(10);
    expect(f.b).toBeCloseTo(2);
    expect(f.r).toBeCloseTo(1);
  });
  it('x constante o 1 punto → null', () => {
    expect(linearFit([{ x: 1, y: 1 }])).toBeNull();
    expect(linearFit([{ x: 1, y: 1 }, { x: 1, y: 2 }])).toBeNull();
  });
});

describe('ritmo vs peso', () => {
  it('más liviano = más rápido: s/km por kg y proyección a la meta', () => {
    const runs = [96, 95, 94, 93, 92, 91, 90].map((kg, i) => run(kg, 300 + (kg - 90) * 7, 5, i + 1));
    const pw = paceWeight(runs, 84);
    expect(pw.verdict.kind).toBe('faster');
    if (pw.verdict.kind !== 'faster') return;
    expect(pw.verdict.sPerKg).toBeCloseTo(7);
    expect(pw.verdict.atTarget).toBeCloseTo(300 - 6 * 7);
    expect(pw.xMin).toBeLessThanOrEqual(84);
  });
  it('pocos datos o poco rango → insuficiente con qué falta', () => {
    const pw = paceWeight([run(90, 300), run(90.5, 305), run(91, 310)], 84);
    expect(pw.verdict).toEqual({ kind: 'insufficient', need: '3 carreras más de 2 km y 0.5 kg más de rango' });
  });
  it('excluye carreras cortas', () => {
    const pw = paceWeight([run(90, 300, 1.5)], 84);
    expect(pw.points).toEqual([]);
  });
  it('sin relación → weak; relación inversa → slower', () => {
    const noise = [96, 95, 94, 93, 92, 91].map((kg, i) => run(kg, [320, 300, 330, 300, 325, 305][i]!, 5, i + 1));
    expect(paceWeight(noise, 84).verdict.kind).toBe('weak');
    const inv = [96, 95, 94, 93, 92, 91].map((kg, i) => run(kg, 300 + (96 - kg) * 6, 5, i + 1));
    const v = paceWeight(inv, 84).verdict;
    expect(v.kind).toBe('slower');
  });
});
