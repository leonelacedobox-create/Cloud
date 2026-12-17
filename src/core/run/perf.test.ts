import { describe, expect, it } from 'vitest';
import { kcalFromTrack } from './calories';
import { elevation } from './elevation';
import type { TrackPoint } from './engine';
import { rollingPace } from './lastKm';
import { smoothPace } from './smoothPace';
import { timeAt } from './vsLast';

/**
 * Presupuesto de CPU por lectura en una carrera de 2 h (7200 puntos): todo lo que la vista en carrera recalcula
 * con cada lectura. Con el teléfono caliente y el GPS prendido no puede pasar de unos pocos ms.
 */
describe('rendimiento por lectura (2 h de carrera)', () => {
  const pts: TrackPoint[] = Array.from({ length: 7200 }, (_, i) => ({ lat: -34.6 + i * 1e-5, lon: -58.4, t: i * 1000, e: i * 1000, d: i * 3.1, s: Math.floor(i / 1800), a: 40 + Math.sin(i / 50) * 10 }));
  it('todo lo que se recalcula por lectura entra en 25 ms', () => {
    const run = () => {
      kcalFromTrack(pts, 80);
      elevation(pts);
      smoothPace(pts);
      rollingPace(pts);
      timeAt(pts, 10_000);
    };
    run(); // calentar el JIT
    const t0 = performance.now();
    for (let i = 0; i < 10; i++) run();
    const per = (performance.now() - t0) / 10;
    expect(per).toBeLessThan(25);
  });
});
