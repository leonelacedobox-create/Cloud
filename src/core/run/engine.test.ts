import { describe, expect, it } from 'vitest';
import { addFix, avgPace, currentPace, elapsedMs, finishRun, initialRun, pauseRun, resumeRun, startRun } from './engine';
import { straightRun } from './sim';

const BA = { lat: -34.6, lon: -58.4 };

describe('motor de carrera', () => {
  it('acumula distancia y tiempo activo', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 100)) s = addFix(s, f); // 3 m/s × 100 s
    expect(s.distanceM).toBeCloseTo(300, 0);
    expect(elapsedMs(s, 100_000)).toBe(100_000);
    expect(avgPace(s.distanceM, 100_000)).toBeCloseTo(333.3, 0); // 5:33/km
    expect(currentPace(s.points)).toBeCloseTo(333.3, 0);
  });

  it('la pausa congela el tiempo y no une tramos', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 10)) s = addFix(s, f);
    s = pauseRun(s, 10_000);
    expect(elapsedMs(s, 50_000)).toBe(10_000);
    // mientras está pausado, las lecturas se ignoran
    const moved = straightRun(BA, 20_000, 3, 0)[0]!;
    expect(addFix(s, { ...moved, lat: moved.lat + 0.01 })).toBe(s);
    s = resumeRun(s, 60_000);
    // reanuda 500 m más adelante: el salto NO suma
    const far = straightRun({ lat: BA.lat + 0.0045, lon: BA.lon }, 60_000, 3, 10);
    for (const f of far) s = addFix(s, f);
    expect(s.distanceM).toBeCloseTo(60, 0);
    expect(new Set(s.points.map((p) => p.s))).toEqual(new Set([0, 1]));
    s = finishRun(s, 70_000);
    expect(s.status).toBe('finished');
    expect(s.activeMs).toBe(20_000);
  });

  it('transiciones inválidas no cambian el estado', () => {
    const idle = initialRun();
    expect(pauseRun(idle, 1)).toBe(idle);
    expect(resumeRun(idle, 1)).toBe(idle);
    expect(finishRun(idle, 1)).toBe(idle);
    const r = startRun(idle, 0);
    expect(startRun(r, 5)).toBe(r);
  });

  it('ritmo actual nulo con poca distancia', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 0.5, 10)) s = addFix(s, f);
    expect(currentPace(s.points)).toBeNull();
    expect(avgPace(s.distanceM, 10_000)).toBeNull();
  });
});

describe('motor + filtro', () => {
  it('ignora un salto de antena aislado', () => {
    let s = startRun(initialRun(), 0);
    const fixes = straightRun(BA, 0, 3, 20);
    fixes[10] = { ...fixes[10]!, lat: fixes[10]!.lat + 0.002 }; // ~220 m de salto
    for (const f of fixes) s = addFix(s, f);
    expect(s.distanceM).toBeCloseTo(60, 0);
    expect(s.rejected.speed).toBe(1);
  });
  it('descarta lecturas imprecisas', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 10, 1, 60)) s = addFix(s, f);
    expect(s.points).toHaveLength(0);
    expect(s.rejected.accuracy).toBe(11);
  });
  it('re-ancla tras saltos consecutivos sin sumar el salto', () => {
    let s = startRun(initialRun(), 0);
    s = addFix(s, straightRun(BA, 0, 3, 0)[0]!); // ancla
    const far = straightRun({ lat: BA.lat + 0.01, lon: BA.lon }, 1000, 3, 10); // 1.1 km de golpe
    for (const f of far) s = addFix(s, f);
    expect(s.rejected.speed).toBe(4); // el 5º se acepta como nueva ancla
    expect(s.distanceM).toBeLessThan(25); // solo lo recorrido tras re-anclar
  });
});

describe('auto-pausa en el motor', () => {
  it('pausa automática marcada y convertible en manual', () => {
    let s = startRun(initialRun(), 0);
    s = pauseRun(s, 10_000, true);
    expect(s.autoPaused).toBe(true);
    expect(s.autoPauses).toBe(1);
    expect(s.activeMs).toBe(10_000);
    s = pauseRun(s, 12_000); // manual encima de auto
    expect(s.autoPaused).toBe(false);
    s = resumeRun(s, 20_000);
    expect(s.autoPaused).toBe(false);
    expect(s.status).toBe('running');
  });
});
