import { describe, expect, it } from 'vitest';
import { addFix, initialRun, pauseRun, startRun } from './engine';
import { gpsQuality, restoreActive, serializeActive } from './persist';
import { straightRun } from './sim';

const BA = { lat: -34.6, lon: -58.4 };

describe('recuperación de carrera', () => {
  it('restaura en pausa cortando el tiempo en el último guardado', () => {
    let s = startRun(initialRun(), 0, { goal: { type: 'distance', value: 5000 } });
    for (const f of straightRun(BA, 0, 3, 100)) s = addFix(s, f);
    const raw = serializeActive(s, 100_000);
    const r = restoreActive(raw, 400_000)!;
    expect(r.status).toBe('paused');
    expect(r.activeMs).toBe(100_000);
    expect(r.points).toHaveLength(s.points.length);
    expect(r.distanceM).toBeCloseTo(300, 0);
    expect(r.goal).toEqual({ type: 'distance', value: 5000 });
  });
  it('descarta finalizadas, viejas o corruptas', () => {
    const p = pauseRun(startRun(initialRun(), 0), 10_000);
    expect(restoreActive(serializeActive(p, 10_000), 10_000 + 13 * 3600_000)).toBeNull();
    expect(restoreActive('{roto', 0)).toBeNull();
    expect(restoreActive(serializeActive(initialRun(), 0), 0)).toBeNull();
    expect(restoreActive(null, 0)).toBeNull();
  });
  it('calidad GPS', () => {
    let s = startRun(initialRun(), 0);
    const fixes = straightRun(BA, 0, 3, 19);
    fixes[5] = { ...fixes[5]!, acc: 80 };
    fixes[6] = { ...fixes[6]!, acc: 80 };
    for (const f of fixes) s = addFix(s, f);
    expect(gpsQuality(s)).toBeCloseTo(90);
  });
});
