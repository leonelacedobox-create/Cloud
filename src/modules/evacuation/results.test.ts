import { describe, expect, it } from 'vitest';
import { DEFAULT_EVAC } from './config';
import { startEvac, type EvacLive } from './engine';
import { debtByDay, debtFor, MAX_LOG, parseLog, parseResult, resultOf, tally, visibleResults, type EvacResult } from './results';

const live = (o: Partial<EvacLive>, cfg = {}): EvacLive => ({ ...startEvac({ ...DEFAULT_EVAC, ...cfg }, 0, { sim: false, distanceM: 0 }), ...o });

describe('evacuación: resultado y deuda', () => {
  it('atrapado con deuda activada: lo que faltaba al helicóptero, hacia arriba a 0,1 km (mínimo 0,1)', () => {
    const caught = live({ phase: 'CAUGHT', baseM: 0, lastM: 1234, gapM: -3, endedAt: 900_000, goAt: 10_000 }, { debtOnCaught: true });
    expect(debtFor(caught)).toBe(1.8); // 3000 − 1234 = 1766 m → 1,8 km
    const r = resultOf(caught, '2026-12-18', 'run1');
    expect(r).toEqual({
      at: 900_000,
      day: '2026-12-18',
      runId: 'run1',
      outcome: 'CAUGHT',
      km: 1.234,
      goalKm: 3,
      hordeKmh: 7.5,
      leadM: 300,
      gapM: 0,
      fleeMs: 890_000,
      debtKm: 1.8,
    });
    expect(debtFor({ ...caught, lastM: 2999.9 })).toBe(0.1);
    // sin la opción, o si no te atraparon: sin deuda
    expect(debtFor({ ...caught, cfg: { ...caught.cfg, debtOnCaught: false } })).toBe(0);
    expect(debtFor({ ...caught, phase: 'ABORTED' })).toBe(0);
    expect(resultOf({ ...caught, phase: 'EXTRACTED', gapM: 87.4 }, '2026-12-18')).toMatchObject({ outcome: 'EXTRACTED', gapM: 87, debtKm: 0, runId: null });
  });

  it('lectura del disco: lo roto se descarta; la deuda nunca supera la distancia ni aparece fuera de una baja', () => {
    const ok: EvacResult = { at: 5, day: '2026-12-18', runId: 'a', outcome: 'CAUGHT', km: 1, goalKm: 3, hordeKmh: 8, leadM: 300, gapM: 0, fleeMs: 1, debtKm: 2 };
    expect(parseResult(ok)).toEqual(ok);
    expect(parseResult({ ...ok, debtKm: 99 })?.debtKm).toBe(3);
    expect(parseResult({ ...ok, outcome: 'EXTRACTED', debtKm: 2 })?.debtKm).toBe(0);
    expect(parseResult({ ...ok, runId: '' })?.runId).toBeNull();
    for (const bad of [null, [], { ...ok, at: NaN }, { ...ok, day: 'ayer' }, { ...ok, outcome: 'WIN' }, { ...ok, km: -1 }, { ...ok, fleeMs: '9' }]) expect(parseResult(bad)).toBeNull();
    // sin repetir (el mismo final una vez), en orden y con tope
    expect(parseLog([{ ...ok, at: 9 }, ok, { ...ok, debtKm: 1 }, 'x']).map((r) => [r.at, r.debtKm])).toEqual([
      [5, 2],
      [9, 2],
    ]);
    expect(parseLog(Array.from({ length: MAX_LOG + 20 }, (_, i) => ({ ...ok, at: i }))).length).toBe(MAX_LOG);
    expect(parseLog({})).toEqual([]);
  });

  it('sumatoria, deuda por día y solo lo que sigue en el historial', () => {
    const base = { goalKm: 3, hordeKmh: 8, leadM: 300, gapM: 0, fleeMs: 1 };
    const log: EvacResult[] = [
      { ...base, at: 1, day: '2026-12-17', runId: 'a', outcome: 'EXTRACTED', km: 3.01, debtKm: 0 },
      { ...base, at: 2, day: '2026-12-18', runId: 'b', outcome: 'CAUGHT', km: 1.2, debtKm: 1.8 },
      { ...base, at: 3, day: '2026-12-18', runId: null, outcome: 'CAUGHT', km: 0.2, debtKm: 2.8 },
      { ...base, at: 4, day: '2026-12-18', runId: 'gone', outcome: 'ABORTED', km: 0.5, debtKm: 0 },
    ];
    const vis = visibleResults(log, new Set(['a', 'b']));
    expect(vis.map((r) => r.at)).toEqual([1, 2, 3]);
    expect(tally(vis)).toEqual({ total: 3, extracted: 1, caught: 2, aborted: 0, km: 4.41, debtKm: 4.6 });
    expect(debtByDay(vis)).toEqual({ '2026-12-18': 4.6 });
  });
});
