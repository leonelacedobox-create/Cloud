import { describe, expect, it } from 'vitest';
import { DEFAULT_EVAC, type EvacConfig } from './config';
import { abortEvac, catchInS, COUNTDOWN_MS, edgeMps, evacFilter, isLive, isOver, leftM, parseLive, progressM, stalled, startEvac, stepEvac, type EvacLive } from './engine';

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
