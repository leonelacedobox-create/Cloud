import { describe, expect, it } from 'vitest';
import { DEFAULT_EVAC, type EvacConfig } from './config';
import {
  abortEvac,
  catchInS,
  COUNTDOWN_MS,
  edgeMps,
  evacFilter,
  forceFrenzy,
  inFrenzy,
  inHotZone,
  isLive,
  isOver,
  leftM,
  parseLive,
  parseTrace,
  progressM,
  SAMPLE_CP,
  SAMPLE_FAST,
  stalled,
  startEvac,
  stepEvac,
  type EvacLive,
} from './engine';

const T0 = 1_800_000_000_000;
const GO = T0 + COUNTDOWN_MS;
/** 7,5 km/h = 2,0833 m/s; ventaja 300 m; helicóptero a 3 km */
const cfg: EvacConfig = { ...DEFAULT_EVAC };

/** Corre `secs` segundos a `mps` con un tick por segundo; devuelve el estado y la distancia real. */
function run(l: EvacLive, from: number, startM: number, mps: number, secs: number) {
  let m = startM;
  for (let i = 1; i <= secs; i++) {
    m += mps;
    l = stepEvac(l, from + i * 1000, m);
    if (isOver(l)) return { l, m, t: from + i * 1000 };
  }
  return { l, m, t: from + secs * 1000 };
}

const go = (c = cfg, sim = false) => stepEvac(startEvac(c, T0, { sim, distanceM: 0 }), GO, 0);

describe('evacuación: cuenta regresiva', () => {
  it('arranca en cuenta regresiva con la ventaja inicial; la horda no se mueve hasta el «ya»', () => {
    const l = startEvac(cfg, T0, { sim: false, distanceM: 120 });
    expect(l.phase).toBe('COUNTDOWN');
    expect(l.gapM).toBe(300);
    const mid = stepEvac(l, T0 + 5000, 140);
    expect(mid.phase).toBe('COUNTDOWN');
    expect(mid.gapM).toBe(300);
    expect(progressM(mid)).toBe(0);
    // lo corrido en la cuenta no cuenta para la extracción: la largada se mueve con el operador
    const g = stepEvac(mid, GO, 150);
    expect(g.phase).toBe('ACTIVE');
    expect(g.baseM).toBe(150);
    expect(leftM(g)).toBe(3000);
  });
});

describe('evacuación: brecha', () => {
  it('a la misma velocidad que la horda, la brecha no se mueve', () => {
    const { l } = run(go(), GO, 0, 7.5 / 3.6, 60);
    expect(l.gapM).toBeCloseTo(300, 6);
    expect(l.phase).toBe('ACTIVE');
  });
  it('más rápido despega, más lento achica: brecha += (vp − vh) × dt', () => {
    const fast = run(go(), GO, 0, 3, 60).l; // +0,9167 m/s
    expect(fast.gapM).toBeCloseTo(300 + (3 - 7.5 / 3.6) * 60, 6);
    const slow = run(go(), GO, 0, 1, 60).l; // −1,0833 m/s
    expect(slow.gapM).toBeCloseTo(300 - (7.5 / 3.6 - 1) * 60, 6);
    expect(slow.hordeM).toBeCloseTo((7.5 / 3.6) * 60, 6);
  });
  it('la brecha no pasa del doble de la ventaja inicial', () => {
    const { l } = run(go(), GO, 0, 6, 600);
    expect(l.gapM).toBe(600);
  });
  it('dt máximo 5 s: un corte de 60 s solo le da 5 s de avance a la horda', () => {
    const l = stepEvac(go(), GO + 60_000, 0);
    expect(l.gapM).toBeCloseTo(300 - (7.5 / 3.6) * 5, 6);
  });
  it('un pico de más de 25 m/s no suma a la brecha (salvo en simulacro); la extracción mide la distancia real', () => {
    const real = stepEvac(go(), GO + 1000, 40);
    expect(real.gapM).toBeCloseTo(300 - 7.5 / 3.6, 6);
    expect(progressM(real)).toBe(40);
    const sim = stepEvac(go(cfg, true), GO + 1000, 40);
    expect(sim.gapM).toBeCloseTo(300 + 40 - 7.5 / 3.6, 6);
  });
  it('un tick del reloj y una lectura con 0,2 s de diferencia no pierden metros', () => {
    let l = go();
    let m = 0;
    for (let i = 1; i <= 30; i++) {
      l = stepEvac(l, GO + i * 1000 - 200, m); // reloj
      m += 3;
      l = stepEvac(l, GO + i * 1000, m); // lectura GPS
    }
    expect(l.gapM).toBeCloseTo(300 + 3 * 30 - (7.5 / 3.6) * 30, 6);
  });
  it('la distancia nunca vuelve atrás ni el tiempo repetido avanza nada', () => {
    const a = stepEvac(go(), GO + 1000, 10);
    expect(stepEvac(a, GO + 1000, 10)).toBe(a);
    const b = stepEvac(a, GO + 2000, 4);
    expect(b.lastM).toBe(10);
    expect(b.gapM).toBeCloseTo(a.gapM - 7.5 / 3.6, 6);
  });
  it('la velocidad del operador se promedia (no salta con una lectura)', () => {
    const { l } = run(go(), GO, 0, 3, 30);
    expect(l.speedMps).toBeGreaterThan(2.9);
    const one = stepEvac(l, l.lastT + 1000, l.lastM); // un segundo quieto
    expect(one.speedMps).toBeGreaterThan(2);
    expect(one.speedMps).toBeLessThan(3);
  });
});

describe('evacuación: estados', () => {
  it('bajo 50 m: crítico; al despegarse vuelve a activo', () => {
    const near = run(go({ ...cfg, initialLeadMeters: 100 }), GO, 0, 0, 25).l; // 100 − 52 = 48 m
    expect(near.phase).toBe('CRITICAL');
    const back = run(near, near.lastT, near.lastM, 5, 5).l;
    expect(back.phase).toBe('ACTIVE');
  });
  it('quieto: atrapado cuando la brecha queda 2 s en 0 (margen por el GPS)', () => {
    // 100 m a 2,0833 m/s = 48 s en llegar a 0; 2 s de margen
    const r = run(go({ ...cfg, initialLeadMeters: 100 }), GO, 0, 0, 120);
    expect(r.l.phase).toBe('CAUGHT');
    expect(r.t - GO).toBe(50_000);
    expect(r.l.endedAt).toBe(r.t);
    expect(r.l.gapM).toBeLessThanOrEqual(0);
  });
  it('si en el margen se despega, no lo atrapan', () => {
    let { l, m, t } = run(go({ ...cfg, initialLeadMeters: 100 }), GO, 0, 0, 49);
    expect(l.gapM).toBeLessThanOrEqual(0);
    expect(l.zeroSince).not.toBeNull();
    // 1 s quieto con la horda encima: hay que recuperar esos 2,08 m antes de que venza el margen
    ({ l } = run(l, t, m, 5, 5));
    expect(l.phase).toBe('CRITICAL');
    expect(l.zeroSince).toBeNull();
  });
  it('más lento que la horda con lecturas que llegan tarde: igual te atrapa (el margen no se reinicia con cada lectura)', () => {
    let l = go({ ...cfg, initialLeadMeters: 100, hordeSpeedKmh: 16 });
    let m = 0;
    let i = 0;
    while (!isOver(l) && i < 200) {
      i++;
      l = stepEvac(l, GO + i * 1000 - 5, m); // reloj: la horda avanza 4,44 m
      m += 2; // la lectura trae 2 m de golpe, 5 ms después
      l = stepEvac(l, GO + i * 1000, m);
    }
    expect(l.phase).toBe('CAUGHT');
    expect(i).toBeLessThan(45); // 100 m / 2,44 m/s ≈ 41 s + margen
  });
  it('extracción: llega al helicóptero con la brecha > 0', () => {
    const r = run(go({ ...cfg, extractionDistanceKm: 1 }), GO, 0, 3, 600);
    expect(r.l.phase).toBe('EXTRACTED');
    expect(r.m).toBeGreaterThanOrEqual(1000);
    expect(r.t - GO).toBe(334_000); // 1000 / 3 → 334 ticks
  });
  it('resuelta, ya no cambia; abortar solo corta una en curso', () => {
    const r = run(go({ ...cfg, extractionDistanceKm: 1 }), GO, 0, 3, 600);
    expect(stepEvac(r.l, r.t + 5000, r.m + 50)).toBe(r.l);
    expect(abortEvac(r.l, r.t + 1)).toBe(r.l);
    const a = abortEvac(go(), GO + 3000);
    expect(a.phase).toBe('ABORTED');
    expect(a.endedAt).toBe(GO + 3000);
    expect(isLive(a)).toBe(false);
    expect(isOver(a)).toBe(true);
  });
});

describe('evacuación: lectura para el HUD', () => {
  it('más lento que la horda: cuánto falta para que te alcance; más rápido: nada', () => {
    const slow = run(go(), GO, 0, 1, 60).l;
    expect(stalled(slow)).toBe(false);
    expect(edgeMps(slow)).toBeCloseTo(1 - 7.5 / 3.6, 1);
    expect(catchInS(slow)).toBeCloseTo(slow.gapM / (7.5 / 3.6 - slow.speedMps), 6);
    const fast = run(go(), GO, 0, 3, 60).l;
    expect(catchInS(fast)).toBeNull();
    expect(edgeMps(fast)).toBeGreaterThan(0.8);
    const still = run(go(), GO, 0, 0, 30).l;
    expect(stalled(still)).toBe(true);
  });
});

describe('evacuación: filtro GPS', () => {
  it('35 m de precisión; tras 10 s sin lectura válida, hasta 50 m; el resto del filtro de siempre', () => {
    expect(evacFilter(T0, T0 + 3000)).toMatchObject({ maxAccuracyM: 35, maxSpeedMs: 11 });
    expect(evacFilter(T0, T0 + 10_000).maxAccuracyM).toBe(35);
    expect(evacFilter(T0, T0 + 10_001).maxAccuracyM).toBe(50);
  });
});

describe('evacuación: lectura del disco', () => {
  it('ida y vuelta exacta', () => {
    const l = run(go(), GO, 0, 3, 20).l;
    expect(parseLive(JSON.parse(JSON.stringify(l)))).toEqual(l);
  });
  it('dato roto: nada; números fuera de rango se acotan', () => {
    for (const d of [null, 1, [], {}, { phase: 'NADA', sim: false }]) expect(parseLive(d)).toBeNull();
    const l = go();
    expect(parseLive({ ...l, gapM: NaN })).toBeNull();
    expect(parseLive({ ...l, gapM: 1e9, surge: 50, speedMps: -3 })).toMatchObject({ gapM: 600, surge: 3, speedMps: 0 });
    expect(parseLive({ ...l, cfg: 'x' })?.cfg).toEqual(DEFAULT_EVAC);
  });
});

describe('evacuación: extras (Parche F)', () => {
  const H = 7.5 / 3.6;

  it('oleadas: frenesí de 40 s a +35 % en un orden fijo por evacuación; sin «Oleadas», nunca', () => {
    const c = { ...cfg, surgeEnabled: true, extractionDistanceKm: 21 };
    const l0 = go(c);
    expect(l0.nextFrenzyS).toBeGreaterThanOrEqual(120);
    expect(l0.nextFrenzyS).toBeLessThanOrEqual(180);
    expect(go(c).nextFrenzyS).toBe(l0.nextFrenzyS); // misma evacuación (mismo arranque): mismo orden
    const first = l0.nextFrenzyS!;
    // a la velocidad de la horda: hasta el frenesí la brecha no se mueve
    let { l, m, t } = run(l0, GO, 0, H, first);
    expect(inFrenzy(l)).toBe(true);
    expect(l.surge).toBe(1.35);
    expect(l.frenzies).toBe(1);
    expect(l.gapM).toBeCloseTo(300, 6);
    ({ l, m, t } = run(l, t, m, H, 40));
    expect(inFrenzy(l)).toBe(false);
    expect(l.surge).toBe(1);
    // 40 s con la horda un 35 % más rápida: 0,35 × 2,083 × 40 ≈ 29 m menos
    expect(l.gapM).toBeCloseTo(300 - 0.35 * H * 40, 4);
    expect(l.nextFrenzyS! - l.clockS).toBeGreaterThanOrEqual(150 - 1);
    expect(l.nextFrenzyS! - l.clockS).toBeLessThanOrEqual(270);
    // muestras: el borde del frenesí queda marcado
    expect(l.trace.some((x) => x[4] & SAMPLE_FAST)).toBe(true);
    const calm = run(go(), GO, 0, H, 600).l;
    expect(calm.nextFrenzyS).toBeNull();
    expect(calm.frenzies).toBe(0);
    expect(calm.gapM).toBeCloseTo(300, 6);
  });

  it('frenesí a mano (panel de prueba): con o sin «Oleadas», no en la cuenta regresiva ni resuelta', () => {
    const cd = startEvac(cfg, T0, { sim: true, distanceM: 0 });
    expect(forceFrenzy(cd)).toBe(cd);
    const l = forceFrenzy(go(cfg, true));
    expect(inFrenzy(l)).toBe(true);
    expect(l.surge).toBe(1.35);
    expect(l.nextFrenzyS).toBeNull();
    const after = run(l, GO, 0, H, 41).l;
    expect(inFrenzy(after)).toBe(false);
    const done = abortEvac(go(), GO + 1000);
    expect(forceFrenzy(done)).toBe(done);
    // con «Oleadas», el programado se corre para no encimarse
    const sched = go({ ...cfg, surgeEnabled: true });
    expect(forceFrenzy(sched).nextFrenzyS).toBeGreaterThanOrEqual(100);
  });

  it('puntos de control al 25, 50 y 75 %: +50 m cada uno (con tope), marcados en las muestras; apagados, nada', () => {
    const c = { ...cfg, checkpoints: true };
    let { l, m, t } = run(go(c), GO, 0, H, 359); // 748 m
    expect(l.cps).toBe(0);
    ({ l, m, t } = run(l, t, m, H, 2)); // 752 m
    expect(l.cps).toBe(1);
    expect(l.gapM).toBeCloseTo(350, 4);
    expect(l.trace.filter((x) => x[4] & SAMPLE_CP)).toHaveLength(1);
    ({ l } = run(l, t, m, H, 800));
    expect(l.cps).toBe(3);
    expect(l.gapM).toBeCloseTo(450, 4);
    // un salto que cruza dos de golpe cuenta los dos (simulacro: sin tope de velocidad)
    const jump = stepEvac(go(c, true), GO + 1000, 1600);
    expect(jump.cps).toBe(2);
    // con la ventaja al tope, el bono no pasa del doble de la inicial
    expect(run(go(c), GO, 0, 6, 200).l.gapM).toBe(600);
    expect(run(go(), GO, 0, H, 800).l.cps).toBe(0);
  });

  it('carga pesada: tu velocidad cuenta al 90 %; a la de la horda perdés terreno, a 8,33 km/h lo sostenés', () => {
    const c = { ...cfg, heavyLoad: true };
    const same = run(go(c), GO, 0, H, 60).l;
    expect(same.gapM).toBeCloseTo(300 - 0.1 * H * 60, 6);
    expect(edgeMps(same)).toBeLessThan(0);
    expect(same.speedMps).toBeGreaterThan(2); // la velocidad que se muestra es la real
    const need = run(go(c), GO, 0, H / 0.9, 60).l;
    expect(need.gapM).toBeCloseTo(300, 6);
  });

  it('extracción caliente: en los últimos 500 m la horda corre +25 %; con un frenesí encima manda el más fuerte', () => {
    const c = { ...cfg, hotExtraction: true };
    let { l, m, t } = run(go(c), GO, 0, 3, 830); // 2490 m: faltan 510
    expect(inHotZone(l)).toBe(false);
    expect(l.surge).toBe(1);
    ({ l, m, t } = run(l, t, m, 3, 5)); // 2505 m
    expect(inHotZone(l)).toBe(true);
    expect(l.surge).toBe(1.25);
    expect(forceFrenzy(l).surge).toBe(1.35);
    ({ l } = run(l, t, m, 3, 300));
    expect(l.phase).toBe('EXTRACTED');
    // sin el interruptor, el último tramo es igual que el resto
    expect(inHotZone(run(go(), GO, 0, 3, 835).l)).toBe(false);
  });

  it('corte de GPS: los metros que trae la primera lectura después del corte cuentan para la brecha (sin pico de velocidad)', () => {
    let { l, m, t } = run(go(), GO, 0, 3, 30);
    const before = l.gapM;
    // 15 s sin lecturas: el reloj sigue y la horda avanza
    for (let i = 1; i <= 15; i++) l = stepEvac(l, t + i * 1000, m);
    expect(l.gapM).toBeCloseTo(before - H * 15, 6);
    expect(stalled(l)).toBe(true);
    // vuelve la señal con los 45 m del corte, 1 s después del último tic
    l = stepEvac(l, t + 16_000, m + 48);
    expect(l.gapM).toBeCloseTo(before - H * 16 + 48, 6);
    expect(l.speedMps).toBeLessThan(3.5); // el promedio toma 48 m en 16 s, no 48 m/s
    // un salto de verdad (500 m en 2 s) sigue sin contar
    const tele = stepEvac(stepEvac(l, l.lastT + 1000, l.lastM + 3), l.lastT + 2000, l.lastM + 503);
    expect(tele.gapM).toBeLessThan(l.gapM + 3);
  });

  it('muestras cada 5 s para el post-mortem; al llenarse se raleán; la última va siempre; lo más cerca que llegó', () => {
    let { l, m, t } = run(go({ ...cfg, extractionDistanceKm: 21 }), GO, 0, 1.5, 60);
    expect(l.trace[0]).toEqual([0, 0, 300, 0, 0]);
    expect(l.trace.map((x) => x[0])).toEqual([0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60]);
    expect(l.trace[12]!.slice(0, 4)).toEqual([60, 90, Math.round(300 - (H - 1.5) * 60), 54]);
    ({ l, m, t } = run(l, t, m, H + 0.5, 1500));
    expect(l.trace.length).toBeLessThanOrEqual(240);
    expect(l.sampleS).toBe(10);
    expect(l.minGapM).toBe(Math.round(300 - (H - 1.5) * 60));
    const more = run(l, t, m, H, 3).l; // 3 s después de la última muestra
    const end = abortEvac(more, more.lastT + 500);
    expect(end.trace[end.trace.length - 1]![0]).toBe(Math.round(end.clockS));
    expect(end.trace.length).toBe(more.trace.length + 1);
  });

  it('lectura del disco: una evacuación de C2 0.0.104 (sin los campos nuevos) sigue; muestras rotas se descartan', () => {
    const l = run(go({ ...cfg, checkpoints: true }), GO, 0, 3, 20).l;
    const old: Record<string, unknown> = { ...l };
    for (const k of ['clockS', 'frenzyUntil', 'nextFrenzyS', 'frenzies', 'cps', 'minGapM', 'moveT', 'trace', 'sampleS']) delete old[k];
    expect(parseLive(old)).toMatchObject({ clockS: 0, frenzyUntil: null, nextFrenzyS: null, frenzies: 0, cps: 0, minGapM: l.gapM, moveT: l.lastT, trace: [], sampleS: 5 });
    expect(parseLive({ ...l, cps: 99, frenzies: -2 })).toMatchObject({ cps: 3, frenzies: 0 });
    expect(parseTrace([[0, 0, 300, 0, 0], 'x', [5, 1], [3, 1, 1, 1, 0], [10, 20.4, -4, 2000, 7], [15, NaN, 0, 0, 0]])).toEqual([
      [0, 0, 300, 0, 0],
      [3, 1, 1, 1, 0],
      [10, 20, 0, 900, 3],
    ]);
    expect(parseTrace('x')).toEqual([]);
  });
});
