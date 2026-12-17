import { describe, expect, it } from 'vitest';
import { offset } from '@/core/gps/geo';
import { detect, newDetector, speedEstimate } from './autopause';

const A = { lat: -34.6, lon: -58.4 };
const fx = (northM: number, t: number, speed: number | null = null) => ({ ...offset(A, northM, 0), t, acc: 5, alt: null, speed });

describe('auto-pausa', () => {
  it('estima velocidad por desplazamiento o Doppler', () => {
    expect(speedEstimate([fx(0, 0), fx(3, 1000), fx(6, 2000), fx(9, 3000)])).toBeCloseTo(3, 1);
    expect(speedEstimate([fx(0, 0, 2.5), fx(0, 1000, 2.7), fx(0, 2000, 2.6)])).toBe(2.6);
    expect(speedEstimate([fx(0, 0)])).toBeNull();
  });

  it('pausa retroactiva tras 5 s frenado y reanuda tras 2 s en movimiento', () => {
    let d = newDetector();
    let pauseAt: number | null = null;
    // corre 10 s a 3 m/s, luego se queda quieto
    for (let i = 0; i <= 10; i++) d = detect(d, fx(i * 3, i * 1000, 3), 'running').d;
    for (let i = 11; i <= 20 && pauseAt === null; i++) {
      const r = detect(d, fx(30, i * 1000, 0.1), 'running');
      d = r.d;
      if (r.action?.type === 'pause') pauseAt = r.action.at;
    }
    expect(pauseAt).toBe(12_000); // la mediana Doppler confirma el frenado 1 lectura después

    let resumeAt: number | null = null;
    for (let i = 21; i <= 30 && resumeAt === null; i++) {
      const r = detect(d, fx(30 + (i - 20) * 3, i * 1000, 3), 'auto');
      d = r.d;
      if (r.action?.type === 'resume') resumeAt = r.action.at;
    }
    expect(resumeAt).toBe(22_000);
  });

  it('un semáforo de 3 s no pausa', () => {
    let d = newDetector();
    let paused = false;
    for (let i = 0; i < 3; i++) d = detect(d, fx(0, i * 1000, 0), 'running').d;
    for (let i = 3; i < 10; i++) {
      const r = detect(d, fx(0, i * 1000, 3), 'running');
      d = r.d;
      paused ||= r.action !== null;
    }
    expect(paused).toBe(false);
  });
});
