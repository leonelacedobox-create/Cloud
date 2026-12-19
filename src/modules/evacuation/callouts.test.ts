import { describe, expect, it } from 'vitest';
import { briefingLine, createVoiceQueue, crossMark, finalLine, markLine, mixFor, VOICE_GAP_MS } from './callouts';
import { DEFAULT_EVAC } from './config';
import { startEvac } from './engine';

describe('evacuación: cola de voz', () => {
  const setup = () => {
    const said: [number, string][] = [];
    let now = 0;
    const q = createVoiceQueue((t) => said.push([now, t]));
    const at = (t: number) => (now = t);
    return { q, said, at };
  };

  it('nunca dos frases a menos de 12 s; lo más urgente primero; lo vencido no se dice', () => {
    const { q, said, at } = setup();
    expect(VOICE_GAP_MS).toBeGreaterThanOrEqual(12_000);
    at(0);
    q.push({ key: 'gap', text: 'cien', prio: 2, at: 0, ttl: 10_000 });
    expect(said).toEqual([[0, 'cien']]);
    at(3000);
    q.push({ key: 'run', text: 'km 1', prio: 0, at: 3000, ttl: 25_000 });
    q.push({ key: 'stall', text: 'frenaste', prio: 1, at: 3000, ttl: 5000 });
    at(9000);
    q.pump(9000);
    expect(said.length).toBe(1);
    // a los 12 s: «frenaste» ya venció (5 s); sale el km
    at(12_000);
    q.pump(12_000);
    expect(said.at(-1)).toEqual([12_000, 'km 1']);
    expect(q.pending).toBe(0);
  });

  it('un aviso nuevo de la misma clase reemplaza al que esperaba (se dice el más fresco)', () => {
    const { q, said, at } = setup();
    q.push({ key: 'gap', text: 'cien', prio: 2, at: 0, ttl: 10_000 });
    at(5000);
    q.push({ key: 'gap', text: 'cincuenta', prio: 2, at: 5000, ttl: 10_000 });
    q.push({ key: 'run', text: 'km 1', prio: 0, at: 5000, ttl: 25_000 });
    at(12_000);
    q.pump(12_000);
    at(24_000);
    q.pump(24_000);
    expect(said.map((x) => x[1])).toEqual(['cien', 'cincuenta', 'km 1']);
    expect(said[2]![0] - said[1]![0]).toBeGreaterThanOrEqual(12_000);
  });

  it('lo urgente (largada, final) no espera: corta, vacía la cola y reinicia la pausa', () => {
    const { q, said, at } = setup();
    q.push({ key: 'brief', text: 'briefing', prio: 3, at: 0, ttl: 0, urgent: true });
    at(2000);
    q.push({ key: 'gap', text: 'cien', prio: 2, at: 2000, ttl: 10_000 });
    at(10_000);
    q.push({ key: 'go', text: 'ya', prio: 3, at: 10_000, ttl: 0, urgent: true });
    expect(said.map((x) => x[1])).toEqual(['briefing', 'ya']);
    expect(q.pending).toBe(0);
    at(15_000);
    q.push({ key: 'gap', text: 'cincuenta', prio: 2, at: 15_000, ttl: 10_000 });
    expect(said.length).toBe(2);
    at(22_000);
    q.pump(22_000);
    expect(said.at(-1)).toEqual([22_000, 'cincuenta']);
  });
});

describe('evacuación: umbrales de la horda', () => {
  it('se anuncian al cruzarlos hacia abajo, una vez; un salto dice solo el más cercano', () => {
    let s: number[] = [];
    const step = (gap: number) => {
      const r = crossMark(s, gap);
      s = r.said;
      return r.mark;
    };
    expect(step(300)).toBeNull();
    expect(step(99)).toBe(100);
    expect(step(90)).toBeNull();
    expect(step(40)).toBe(50);
    expect(step(24)).toBe(25);
    expect(step(5)).toBe(10);
    expect(step(0)).toBeNull();
  });

  it('se rearman cuando la ventaja vuelve a abrirse (con margen: no repite por ruido del GPS)', () => {
    let s = crossMark([], 45).said;
    expect(s).toEqual([100, 50]);
    // 45 → 60 (por debajo de 50 + 15): sigue dicho; volver a 48 no repite
    s = crossMark(s, 60).said;
    expect(crossMark(s, 48).mark).toBeNull();
    // 70: rearmado el 50; volver a bajar lo dice otra vez (el 100 sigue dicho hasta pasar 130)
    s = crossMark(s, 70).said;
    expect(s).toEqual([100]);
    expect(crossMark(s, 49).mark).toBe(50);
    expect(crossMark(crossMark(s, 140).said, 95).mark).toBe(100);
  });
});

describe('evacuación: mezcla y frases', () => {
  it('más cerca: horda más fuerte y más nítida, latido más rápido; resuelta: silencio', () => {
    const far = mixFor(300, 'ACTIVE');
    const mid = mixFor(80, 'ACTIVE');
    const near = mixFor(10, 'CRITICAL');
    expect(far.bpm).toBe(0);
    expect(far.horde).toBeGreaterThan(0);
    expect(mid.horde).toBeGreaterThan(far.horde);
    expect(near.horde).toBeGreaterThan(mid.horde);
    expect(near.cutoff).toBeGreaterThan(mid.cutoff);
    expect(near.bpm).toBeGreaterThan(mid.bpm);
    expect(mixFor(-1, 'CRITICAL').bpm).toBe(150);
    for (const p of ['CAUGHT', 'EXTRACTED', 'ABORTED', 'IDLE'] as const) expect(mixFor(10, p)).toMatchObject({ horde: 0, bpm: 0 });
  });

  it('briefing, umbrales y final en castellano, con los números de la configuración', () => {
    expect(briefingLine(DEFAULT_EVAC, false)).toBe(
      'Protocolo de evacuación. Horda a 300 metros, a 7,5 kilómetros por hora. Helicóptero a 3 kilómetros. Guardá el teléfono.',
    );
    expect(briefingLine(DEFAULT_EVAC, true)).toMatch(/^Simulacro de evacuación\./);
    // 1 km en singular (C2 0.0.107); 1,5 km en plural
    expect(briefingLine({ ...DEFAULT_EVAC, extractionDistanceKm: 1 }, true)).toContain('Helicóptero a 1 kilómetro. Guardá');
    expect(briefingLine({ ...DEFAULT_EVAC, extractionDistanceKm: 1.5 }, true)).toContain('Helicóptero a 1,5 kilómetros. Guardá');
    expect(markLine(50)).toBe('Horda a 50 metros. Crítico. Corré.');
    const l = startEvac(DEFAULT_EVAC, 0, { sim: false, distanceM: 0 });
    expect(finalLine({ ...l, phase: 'EXTRACTED', baseM: 0, lastM: 3010, gapM: 120 })).toBe('Extracción completada. 3,01 kilómetros reales. La horda quedó a 120 metros.');
    expect(finalLine({ ...l, phase: 'CAUGHT' })).toMatch(/^Baja en combate\./);
    expect(finalLine({ ...l, phase: 'ABORTED' })).toMatch(/abortada/);
    expect(finalLine({ ...l, sim: true, phase: 'ABORTED' })).toBe('Simulacro terminado.');
  });
});
