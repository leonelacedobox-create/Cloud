import { describe, expect, it } from 'vitest';
import { DEFAULT_EVAC } from './config';
import { kcalLine, moodOf, pick, pushLine, pushM, reportLine, SUPPORT, supportAfterS, supportLine, TIPS, type Report } from './companion';
import { startEvac } from './engine';

const R: Report = { minute: 3, gapM: 350, prevGapM: 300, leftM: 2500, radar: true, maxGapM: 600 };

describe('voz de la base: parte de situación (C2 0.0.107)', () => {
  it('con radar: la horda en metros, lo ganado o perdido desde el parte anterior y lo que falta', () => {
    expect(reportLine(R)).toBe('Minuto 3. Horda a 350 metros: les sacaste 50. Faltan 2,5 kilómetros.');
    expect(reportLine({ ...R, minute: 6, gapM: 333, prevGapM: 350, leftM: 2200 })).toBe('Minuto 6. Horda a 333 metros: te descontaron 17. Faltan 2,2 kilómetros.');
    expect(reportLine({ ...R, gapM: 305 })).toBe('Minuto 3. Horda a 305 metros, sin cambios. Faltan 2,5 kilómetros.');
    // tras recuperar la app no hay con qué comparar
    expect(reportLine({ ...R, prevGapM: null })).toBe('Minuto 3. Horda a 350 metros. Faltan 2,5 kilómetros.');
    // con la ventaja en el tope, «sin cambios» no es ir parejo: la tenés a raya
    expect(reportLine({ ...R, gapM: 600, prevGapM: 590 })).toBe('Minuto 3. Horda a 600 metros: la tenés a raya. Faltan 2,5 kilómetros.');
    expect(reportLine({ ...R, gapM: 600, prevGapM: 600 })).toContain('la tenés a raya');
  });

  it('lo que falta: metros redondeados bajo 1 km, «1 kilómetro» en singular, sin «coma cero»', () => {
    expect(reportLine({ ...R, leftM: 804 })).toMatch(/Faltan 800 metros\.$/);
    expect(reportLine({ ...R, leftM: 3 })).toMatch(/Faltan 10 metros\.$/);
    expect(reportLine({ ...R, leftM: 1020 })).toMatch(/Faltan 1 kilómetro\.$/);
    expect(reportLine({ ...R, leftM: 2000 })).toMatch(/Faltan 2 kilómetros\.$/);
    expect(reportLine({ ...R, minute: 12, leftM: 12_340 })).toMatch(/^Minuto 12\..*Faltan 12,3 kilómetros\.$/);
  });

  it('sin radar: la horda en palabras (nunca en metros) y lo ganado o perdido con palabras que rotan', () => {
    const nr = { ...R, radar: false };
    expect(reportLine({ ...nr, gapM: 200, prevGapM: 150 })).toBe('Minuto 3. La horda está lejos y se está quedando. Faltan 2,5 kilómetros.');
    expect(reportLine({ ...nr, gapM: 120, prevGapM: 160 })).toBe('Minuto 3. La horda está cerca y se acerca. Faltan 2,5 kilómetros.');
    expect(reportLine({ ...nr, gapM: 30, prevGapM: 60 })).toContain('La horda está encima');
    const three = [0, 1, 2].map((n) => reportLine({ ...nr, gapM: 200, prevGapM: 150, n }));
    expect(new Set(three).size).toBe(3);
    for (const t of three) expect(t).not.toMatch(/horda[^.]*\d/i);
  });
});

describe('voz de la base: apoyo', () => {
  it('cómo venís: más de 0,7 km/h a favor o en contra de la horda (con la carga, si la hay)', () => {
    const l = startEvac({ ...DEFAULT_EVAC, hordeSpeedKmh: 8 }, 0, { sim: true, distanceM: 0 });
    expect(moodOf({ ...l, speedMps: 9 / 3.6 })).toBe('gaining');
    expect(moodOf({ ...l, speedMps: 7 / 3.6 })).toBe('losing');
    expect(moodOf({ ...l, speedMps: 8.5 / 3.6 })).toBe('steady');
    // a la par de la horda vas parejo; con carga pesada esos 8 km/h cuentan 7,2: perdés
    expect(moodOf({ ...l, speedMps: 8 / 3.6 })).toBe('steady');
    expect(moodOf({ ...l, cfg: { ...l.cfg, heavyLoad: true }, speedMps: 8 / 3.6 })).toBe('losing');
  });

  it('rotación: todas las frases antes de repetir y nunca la misma dos veces seguidas', () => {
    for (const seed of [1, 1_800_000_000_000, 987_654_321]) {
      const list = SUPPORT.gaining;
      const seq = Array.from({ length: list.length * 5 }, (_, n) => pick(list, seed, n));
      for (let r = 0; r < 5; r++) expect(new Set(seq.slice(r * list.length, (r + 1) * list.length)).size).toBe(list.length);
      for (let i = 1; i < seq.length; i++) expect(seq[i]).not.toBe(seq[i - 1]);
      // la misma evacuación, el mismo orden (al recargar no cambia)
      expect(Array.from({ length: 10 }, (_, n) => pick(list, seed, n))).toEqual(seq.slice(0, 10));
    }
    // otra evacuación, otro orden
    const a = Array.from({ length: 8 }, (_, n) => pick(SUPPORT.steady, 1, n));
    const b = Array.from({ length: 8 }, (_, n) => pick(SUPPORT.steady, 2, n));
    expect(a).not.toEqual(b);
  });

  it('cada tercero las kcal reales (si pasan de 20), cada cuarto un consejo (si no venís perdiendo); si no, según cómo venís', () => {
    const counts: Record<string, number> = {};
    const turn = (k: string) => ((counts[k] = (counts[k] ?? 0) + 1), counts[k]! - 1);
    expect(SUPPORT.gaining).toContain(supportLine(0, 'gaining', 300, 1, turn));
    expect(supportLine(2, 'gaining', 312, 1, turn)).toBe('Llevás 312 kilocalorías. Cada una cuenta.');
    expect(SUPPORT.steady).toContain(supportLine(2, 'steady', 12, 1, turn)); // pocas kcal: no se dicen
    expect(SUPPORT.losing).toContain(supportLine(2, 'losing', null, 1, turn)); // simulacro: sin kcal
    expect(TIPS).toContain(supportLine(3, 'steady', null, 1, turn));
    expect(SUPPORT.losing).toContain(supportLine(3, 'losing', null, 1, turn)); // perdiendo: nada de clases
    expect(kcalLine(150, 1)).toBe('Van 150 kilocalorías. El déficit también se gana corriendo.');
  });

  it('cuándo: el primero entre 75 y 135 s del «ya», los siguientes entre 150 y 240 s; fijo por evacuación', () => {
    for (let seed = 0; seed < 200; seed++) {
      const a = supportAfterS(seed * 7919, 0);
      const b = supportAfterS(seed * 7919, 3);
      expect(a).toBeGreaterThanOrEqual(75);
      expect(a).toBeLessThanOrEqual(135);
      expect(b).toBeGreaterThanOrEqual(150);
      expect(b).toBeLessThanOrEqual(240);
      expect(supportAfterS(seed * 7919, 3)).toBe(b);
    }
  });

  it('último empujón: al 92 % del camino, como mucho a 300 m', () => {
    expect(pushM(1)).toBe(80);
    expect(pushM(3)).toBe(240);
    expect(pushM(10)).toBe(300);
    expect(pushLine(240, 0)).toBe('Faltan 240 metros. Ya se escucha el rotor. Todo lo que te quede.');
    expect(pushLine(240, 1)).toBe('240 metros. La escalera está bajando. ¡Vamos!');
  });

  it('frases cortas para la voz (unos 10 s como mucho) y sin repetidas', () => {
    const all = [...SUPPORT.gaining, ...SUPPORT.losing, ...SUPPORT.steady, ...TIPS];
    for (const t of all) expect(t.length).toBeLessThanOrEqual(110);
    expect(new Set(all).size).toBe(all.length);
  });
});
