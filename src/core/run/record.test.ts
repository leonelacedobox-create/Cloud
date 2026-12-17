import { describe, expect, it } from 'vitest';
import { addFix, finishRun, initialRun, pauseRun, resumeRun, startRun } from './engine';
import { bestEffortMs, buildRecord, decodeRoute, parseRecord, recordIssues, recordSplits } from './record';
import { straightRun } from './sim';

const BA = { lat: -34.6, lon: -58.4 };

function sampleRun() {
  let s = startRun(initialRun(), 0);
  for (const f of straightRun(BA, 0, 3, 600)) s = addFix(s, f); // 1.8 km
  s = pauseRun(s, 600_000);
  s = resumeRun(s, 700_000);
  const last = s.points[s.points.length - 1]!;
  for (const f of straightRun({ lat: last.lat, lon: last.lon + 0.001 }, 700_000, 4, 300)) s = addFix(s, f); // 1.2 km más rápido
  return finishRun(s, 1_000_000);
}

describe('registro de carrera', () => {
  it('mejor esfuerzo por ventana', () => {
    const s = sampleRun();
    const b1 = bestEffortMs(s.points, 1000)!;
    expect(b1 / 1000).toBeCloseTo(250, -1); // 1 km a 4 m/s
    expect(bestEffortMs(s.points, 5000)).toBeNull();
  });

  it('comprime la ruta y la reconstruye fiel', () => {
    const s = sampleRun();
    const r = buildRecord(s, 80, 'x');
    expect(r.route).toHaveLength(2); // dos tramos
    const pts = decodeRoute(r.route);
    expect(pts.length).toBeLessThan(10); // rectas → casi todo se simplifica
    expect(pts[pts.length - 1]!.d).toBeCloseTo(s.distanceM, -1);
    expect(JSON.stringify(r).length).toBeLessThan(1000);
    expect(r.splitsMs).toHaveLength(3);
  });

  it('valida al parsear', () => {
    const r = buildRecord(sampleRun(), 80, 'x');
    expect(parseRecord(JSON.parse(JSON.stringify(r)))).toEqual(r);
    expect(parseRecord({ id: 'x' })).toBeNull();
  });
});

describe('vista de registro', () => {
  it('parciales acumulados', () => {
    const r = buildRecord(sampleRun(), 80, 'x');
    const sp = recordSplits(r);
    expect(sp.map((x) => x.km)).toEqual([1, 2, 3]);
    expect(sp[2]!.atMs).toBe(r.splitsMs[0]! + r.splitsMs[1]! + r.splitsMs[2]!);
  });
});

describe('desnivel en el registro', () => {
  it('se guarda con altitud y se omite sin ella', () => {
    let s = startRun(initialRun(), 0);
    straightRun(BA, 0, 3, 300).forEach((f, i) => (s = addFix(s, { ...f, alt: 100 + i / 10 }))); // sube 30 m
    s = finishRun(s, 300_000);
    const r = buildRecord(s, 80, 'x');
    expect(r.elevGainM).toBeGreaterThanOrEqual(28);
    expect(parseRecord(JSON.parse(JSON.stringify(r)))!.elevGainM).toBe(r.elevGainM);
    expect(buildRecord(sampleRun(), 80, 'y').elevGainM).toBeUndefined();
    expect(parseRecord({ ...r, elevGainM: -4 })!.elevGainM).toBeUndefined();
  });
});

describe('rutas sospechosas guardadas', () => {
  it('marca vehículo y corta; respeta las revisadas y no mide huecos de una ruta simplificada', () => {
    const r = buildRecord(sampleRun(), 80, 'z');
    expect(recordIssues(r)).toEqual([]);
    expect(recordIssues({ ...r, maxSpeedMs: 15 })).toEqual(['vehicle']);
    expect(recordIssues({ ...r, distanceM: 150 })).toEqual(['short']);
    expect(recordIssues({ ...r, maxSpeedMs: 15, reviewed: true })).toEqual([]);
    expect(parseRecord({ ...r, reviewed: true })!.reviewed).toBe(true);
  });
});
