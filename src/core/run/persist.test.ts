import { describe, expect, it } from 'vitest';
import { addFix, initialRun, pauseRun, startRun } from './engine';
import { gpsQuality, packPoints, restoreActive, serializeActive, unpackPoints } from './persist';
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
  it('la altitud sobrevive al cierre (y una carrera sin altitud no guarda nada extra)', () => {
    let s = startRun(initialRun(), 0);
    straightRun(BA, 0, 3, 60).forEach((f, i) => (s = addFix(s, { ...f, alt: i % 3 === 0 ? null : 120.3 + i / 10 })));
    const r = restoreActive(serializeActive(s, 60_000), 61_000)!;
    expect(r.points.map((p) => p.a)).toEqual(s.points.map((p) => (p.a === undefined ? undefined : Math.round(p.a * 10) / 10)));
    let flat = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 20)) flat = addFix(flat, f);
    expect(serializeActive(flat, 20_000)).not.toContain('"alt"');
  });
  it('descarta finalizadas, viejas o corruptas', () => {
    const p = pauseRun(startRun(initialRun(), 0), 10_000);
    expect(restoreActive(serializeActive(p, 10_000), 10_000 + 13 * 3600_000)).toBeNull();
    expect(restoreActive('{roto', 0)).toBeNull();
    expect(restoreActive(serializeActive(initialRun(), 0), 0)).toBeNull();
    expect(restoreActive(null, 0)).toBeNull();
  });
  it('los puntos van compactos y vuelven con 0,1 m / 1 ms de precisión', () => {
    const t0 = 1_766_000_000_000;
    let s = startRun(initialRun(), t0);
    for (const f of straightRun(BA, t0, 3.1, 1800)) s = addFix(s, { ...f, lat: f.lat + Math.sin(f.t) * 1e-5 });
    s = pauseRun(s, t0 + 1_800_000);
    const raw = serializeActive(s, t0 + 1_800_000);
    const old = JSON.stringify({ ...s, anchor: null, savedAt: t0 + 1_800_000 });
    expect(raw.length).toBeLessThan(old.length / 6);
    expect(raw).not.toContain('"points"');
    const r = restoreActive(raw, t0 + 1_900_000)!;
    expect(r.points).toHaveLength(s.points.length);
    r.points.forEach((p, i) => {
      const q = s.points[i]!;
      expect(Math.abs(p.lat - q.lat)).toBeLessThan(6e-7);
      expect(Math.abs(p.lon - q.lon)).toBeLessThan(6e-7);
      expect(p.t).toBe(q.t);
      expect(p.e).toBe(q.e);
      expect(Math.abs(p.d - q.d)).toBeLessThanOrEqual(0.05 + 1e-9);
      expect(p.s).toBe(q.s);
    });
    expect(r.distanceM).toBe(s.distanceM);
  });
  it('recupera el formato viejo (puntos en JSON) y tramos después de pausas', () => {
    let s = startRun(initialRun(), 0);
    for (const f of straightRun(BA, 0, 3, 60)) s = addFix(s, f);
    const old = JSON.stringify({ ...s, anchor: null, savedAt: 60_000 });
    expect(restoreActive(old, 70_000)!.points).toEqual(s.points);
    const pts = [
      { lat: -34.6, lon: -58.4, t: 5, e: 0, d: 0, s: 0 },
      { lat: -34.60001, lon: -58.40002, t: 43_200_000, e: 43_199_000, d: 99_999.9, s: 3 },
    ];
    expect(unpackPoints(packPoints(pts, 0), 0)).toEqual(pts);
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
