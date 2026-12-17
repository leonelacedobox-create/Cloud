import { describe, expect, it } from 'vitest';
import { kcalFromTrack, runningKcal } from './calories';
import { addFix, initialRun, startRun } from './engine';
import { straightRun } from './sim';

const BA = { lat: -34.6, lon: -58.4 };

describe('calorías', () => {
  it('fórmula base: kg × km × 1.036', () => {
    expect(runningKcal(90, 5)).toBeCloseTo(466.2);
  });
  it('ruta corriendo ≈ fórmula base; caminando cuesta menos', () => {
    let run = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 334)) run = addFix(run, f); // ~1 km a 3 m/s
    const k = kcalFromTrack(run.points, 80);
    expect(k).toBeCloseTo(runningKcal(80, run.distanceM / 1000), 1);

    let walk = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 1.4, 700, 2)) walk = addFix(walk, f);
    expect(kcalFromTrack(walk.points, 80)).toBeCloseTo(80 * (walk.distanceM / 1000) * 0.6, 1);
  });
});
