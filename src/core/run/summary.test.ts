import { describe, expect, it } from 'vitest';
import { addFix, finishRun, initialRun, startRun } from './engine';
import { straightRun } from './sim';
import { maxSpeed, summarize, verdict } from './summary';

const BA = { lat: -34.6, lon: -58.4 };

describe('resumen', () => {
  it('velocidad máxima sostenida ignora el arranque lento', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 2.5, 60)) s = addFix(s, f);
    const last = s.points[s.points.length - 1]!;
    for (const f of straightRun(last, 61_000, 4, 30)) s = addFix(s, f);
    expect(maxSpeed(s.points)).toBeCloseTo(4, 1);
  });
  it('resume y emite veredicto', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 1200, 2)) s = addFix(s, f); // 3.6 km
    s = finishRun(s, 1_200_000);
    const sum = summarize(s, 85);
    expect(sum.distanceM).toBeCloseTo(3600, -1);
    expect(sum.avgPaceS).toBeCloseTo(333.3, 0);
    expect(sum.durationMs).toBe(1_200_000);
    expect(verdict(sum).tone).toBe('ok');
    expect(verdict({ ...sum, distanceM: 500 }).tone).toBe('alert');
  });
});
