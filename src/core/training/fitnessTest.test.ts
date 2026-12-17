import { describe, expect, it } from 'vitest';
import { addFix, finishRun, initialRun, startRun } from '@/core/run/engine';
import { restoreActive, serializeActive } from '@/core/run/persist';
import { buildRecord, parseRecord, type RunRecord } from '@/core/run/record';
import { straightRun } from '@/core/run/sim';
import { TEST_GOAL, testDelta, testHistory, testResult, vo2Band, vo2Cooper, vo2Km1 } from './fitnessTest';

const BA = { lat: -34.6, lon: -58.4 };
const rec = (o: Partial<RunRecord>): RunRecord =>
  ({
    id: 'r',
    date: '2026-12-01',
    startedAt: Date.parse('2026-12-01T10:00:00Z'),
    endedAt: 0,
    durationMs: 0,
    distanceM: 0,
    kcal: 0,
    avgPaceS: null,
    maxSpeedMs: 0,
    splitsMs: [],
    best1kMs: null,
    best5kMs: null,
    route: [],
    source: 'gps',
    kg: 80,
    goal: null,
    targetPaceS: null,
    intervals: null,
    ...o,
  }) as RunRecord;

describe('prueba de esfuerzo', () => {
  it('fórmulas: Cooper y 1 km', () => {
    expect(vo2Cooper(2400)).toBe(42.4);
    expect(vo2Cooper(2800)).toBe(51.3);
    expect(vo2Km1(300_000)).toBe(43.5); // 5:00 → 200 m/min
    expect(vo2Km1(240_000)).toBe(53.5);
    expect(vo2Band(42.4)).toBe('good');
    expect(vo2Band(29)).toBe('poor');
    expect(vo2Band(60)).toBe('elite');
  });

  it('resultado: el km sale del primer parcial; Cooper de la distancia a las 12:00', () => {
    const k = testResult(rec({ test: 'km1', distanceM: 1003, durationMs: 301_000, splitsMs: [299_400] }))!;
    expect(k).toMatchObject({ valid: true, timeMs: 299_400, distanceM: 1000 });
    expect(k.vo2).toBeCloseTo(43.6, 1);
    const c = testResult(rec({ test: 'cooper12', distanceM: 2512, durationMs: 720_000 }))!;
    expect(c).toMatchObject({ valid: true, distanceM: 2512, vo2: 44.9 });
    // cerrado tarde: se lleva a 12 min
    expect(testResult(rec({ test: 'cooper12', distanceM: 2600, durationMs: 780_000 }))!.distanceM).toBe(2400);
    expect(testResult(rec({ distanceM: 2600 }))).toBeNull(); // carrera común
  });

  it('incompletas o imposibles no cuentan', () => {
    expect(testResult(rec({ test: 'km1', distanceM: 640, durationMs: 200_000 }))).toMatchObject({ valid: false });
    expect(testResult(rec({ test: 'km1', distanceM: 1000, durationMs: 90_000, splitsMs: [90_000] }))!.why).toMatch(/vehículo/);
    expect(testResult(rec({ test: 'cooper12', distanceM: 1500, durationMs: 400_000 }))!.why).toMatch(/Cortaste a los 6 min/);
    expect(testResult(rec({ test: 'cooper12', distanceM: 6000, durationMs: 720_000 }))!.valid).toBe(false);
  });

  it('historial y comparación con la anterior', () => {
    const a = rec({ id: 'a', test: 'km1', distanceM: 1000, durationMs: 330_000, splitsMs: [330_000] });
    const b = rec({ id: 'b', startedAt: a.startedAt + 28 * 86_400_000, test: 'km1', distanceM: 1000, durationMs: 310_000, splitsMs: [310_000] });
    const bad = rec({ id: 'x', test: 'km1', distanceM: 300, durationMs: 90_000 });
    const h = testHistory([b, bad, a], 'km1');
    expect(h.map((x) => x.runId)).toEqual(['a', 'b']);
    expect(testDelta(h[1]!, h[0])).toMatchObject({ gain: 20, days: 28 });
    expect(testDelta(h[1]!, h[0])!.vo2).toBeGreaterThan(0);
    expect(testDelta(h[0]!, undefined)).toBeNull();
  });

  it('la marca de prueba viaja en la carrera viva, el guardado anti-cierre y el registro', () => {
    let s = startRun(initialRun(), 0, { goal: TEST_GOAL.km1, test: 'km1' });
    expect(s.test).toBe('km1');
    for (const f of straightRun(BA, 0, 4, 300)) s = addFix(s, f);
    expect(restoreActive(serializeActive(s, 300_000), 300_000)!.test).toBe('km1');
    const r = buildRecord(finishRun(s, 300_000), 80, 'z');
    expect(r.test).toBe('km1');
    expect(parseRecord(JSON.parse(JSON.stringify(r)))!.test).toBe('km1');
    expect(parseRecord({ ...r, test: 'maraton' })!.test).toBeUndefined();
    expect(startRun(initialRun(), 0).test).toBeUndefined();
  });
});
