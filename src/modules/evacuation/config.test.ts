import { describe, expect, it } from 'vitest';
import { caughtStandingS, checkpointM, DEFAULT_EVAC, extractAtHordeS, hordePaceS, hotZoneM, minPaceS, needKmh, normalizeEvac } from './config';
import { evacStore, parseEvac, resetEvacConfig, setEvacConfig } from './storageAdapter';

describe('evacuación: configuración guardada', () => {
  it('sin nada guardado arranca con los valores por defecto', () => {
    expect(evacStore.get()).toEqual({ config: DEFAULT_EVAC, live: null, log: [] });
    expect(DEFAULT_EVAC).toEqual({
      extractionDistanceKm: 3,
      hordeSpeedKmh: 7.5,
      initialLeadMeters: 300,
      surgeEnabled: false,
      noRadarMode: false,
      debtOnCaught: false,
      ambience: true,
      checkpoints: false,
      heavyLoad: false,
      hotExtraction: false,
      qaPanel: false,
      reportEveryMin: 3,
      support: true,
      story: 'auto',
    });
  });

  it('lo que falta toma el valor por defecto y lo desconocido se descarta (formato viejo o futuro parcial)', () => {
    expect(normalizeEvac({ hordeSpeedKmh: 10, extra: 1 })).toEqual({ ...DEFAULT_EVAC, hordeSpeedKmh: 10 });
    expect(normalizeEvac(undefined)).toEqual(DEFAULT_EVAC);
    expect(parseEvac({})).toEqual({ config: DEFAULT_EVAC, live: null, log: [] });
    // formato de C2 0.0.100 (sin «live»): se lee igual
    expect(parseEvac({ config: { noRadarMode: true }, stats: [] })).toEqual({ config: { ...DEFAULT_EVAC, noRadarMode: true }, live: null, log: [] });
    expect(parseEvac({ config: {}, live: { phase: 'ROTO' } })).toEqual({ config: DEFAULT_EVAC, live: null, log: [] });
    // formato de C2 0.0.102 (sin «ambience»): el sonido de la horda arranca prendido; apagado a propósito se respeta
    expect(normalizeEvac({ hordeSpeedKmh: 9 }).ambience).toBe(true);
    expect(normalizeEvac({ ambience: false }).ambience).toBe(false);
    // formato de C2 0.0.104 (sin los extras del Parche F): todos apagados, la persecución juega igual que antes
    const old = { extractionDistanceKm: 5, hordeSpeedKmh: 9, initialLeadMeters: 200, surgeEnabled: true, noRadarMode: false, debtOnCaught: true, ambience: false };
    expect(normalizeEvac(old)).toEqual({ ...old, checkpoints: false, heavyLoad: false, hotExtraction: false, qaPanel: false, reportEveryMin: 3, support: true, story: 'auto' });
    expect(normalizeEvac({ checkpoints: true, heavyLoad: 1, hotExtraction: 'sí', qaPanel: true })).toMatchObject({ checkpoints: true, heavyLoad: false, hotExtraction: false, qaPanel: true });
  });

  it('voz de la base (C2 0.0.107): lo guardado por la 0.0.106 toma parte cada 3 min, apoyo e historias que rotan', () => {
    const v106 = { ...DEFAULT_EVAC } as Record<string, unknown>;
    delete v106.reportEveryMin;
    delete v106.support;
    delete v106.story;
    expect(normalizeEvac(v106)).toEqual(DEFAULT_EVAC);
    // lo elegido se respeta; lo que no es una opción vuelve al defecto
    expect(normalizeEvac({ reportEveryMin: 5, support: false, story: 'faro' })).toMatchObject({ reportEveryMin: 5, support: false, story: 'faro' });
    expect(normalizeEvac({ reportEveryMin: 0, story: 'off' })).toMatchObject({ reportEveryMin: 0, story: 'off' });
    for (const reportEveryMin of [4, -1, '3', 2.5, NaN, null]) expect(normalizeEvac({ reportEveryMin }).reportEveryMin).toBe(3);
    for (const story of ['otra', 1, null, 'AUTO']) expect(normalizeEvac({ story }).story).toBe('auto');
    expect(normalizeEvac({ support: 'no' }).support).toBe(true);
  });

  it('números rotos vuelven al defecto; fuera de rango se recortan; se redondea al paso', () => {
    expect(normalizeEvac({ hordeSpeedKmh: NaN, extractionDistanceKm: Infinity, initialLeadMeters: '500' })).toEqual(DEFAULT_EVAC);
    expect(normalizeEvac({ hordeSpeedKmh: 1e308, extractionDistanceKm: -5, initialLeadMeters: 0 })).toMatchObject({
      hordeSpeedKmh: 16,
      extractionDistanceKm: 1,
      initialLeadMeters: 100,
    });
    expect(normalizeEvac({ hordeSpeedKmh: 8.26, extractionDistanceKm: 4.74, initialLeadMeters: 333 })).toMatchObject({
      hordeSpeedKmh: 8.5,
      extractionDistanceKm: 4.5,
      initialLeadMeters: 350,
    });
    expect(normalizeEvac({ surgeEnabled: 'sí', debtOnCaught: 1, ambience: 'no' })).toEqual(DEFAULT_EVAC);
  });

  it('dato que no es objeto: dañado (el respaldo lo marca, no lo pisa callado)', () => {
    for (const d of [null, 3, 'x', [], true]) expect(parseEvac(d)).toBeNull();
    expect(evacStore.validate({ v: 1, data: [] }).status).toBe('invalid');
    expect(evacStore.validate({ v: 2, data: {} }).status).toBe('future');
    const ok = evacStore.validate({ v: 1, data: { config: { hordeSpeedKmh: 12 } } });
    expect(ok.status === 'ok' && ok.value.config.hordeSpeedKmh).toBe(12);
  });

  it('cambiar un campo pasa por los mismos topes y el resto queda', () => {
    setEvacConfig({ hordeSpeedKmh: 99, surgeEnabled: true });
    expect(evacStore.get().config).toEqual({ ...DEFAULT_EVAC, hordeSpeedKmh: 16, surgeEnabled: true });
    setEvacConfig({ initialLeadMeters: 500 });
    expect(evacStore.get().config).toMatchObject({ hordeSpeedKmh: 16, surgeEnabled: true, initialLeadMeters: 500 });
    resetEvacConfig();
    expect(evacStore.get().config).toEqual(DEFAULT_EVAC);
  });

  it('cuentas del briefing: ritmo de la horda, tiempo a la extracción y tiempo quieto', () => {
    expect(hordePaceS(DEFAULT_EVAC)).toBe(480); // 7,5 km/h = 8:00/km
    expect(extractAtHordeS(DEFAULT_EVAC)).toBe(1440); // 3 km a 8:00/km = 24 min
    expect(caughtStandingS(DEFAULT_EVAC)).toBeCloseTo(144); // 300 m a 2,083 m/s
    expect(minPaceS(DEFAULT_EVAC)).toBe(480);
  });

  it('extras: carga pesada pide 11 % más de velocidad; zona caliente y puntos de control según el camino', () => {
    const load = { ...DEFAULT_EVAC, heavyLoad: true };
    expect(needKmh(load)).toBeCloseTo(7.5 / 0.9, 6); // 8,33 km/h
    expect(minPaceS(load)).toBeCloseTo(432, 6); // 7:12/km
    expect(hordePaceS(load)).toBe(480); // la horda no cambia
    expect(extractAtHordeS(load)).toBeCloseTo(1296, 6);
    expect(hotZoneM(DEFAULT_EVAC)).toBe(500);
    expect(hotZoneM({ ...DEFAULT_EVAC, extractionDistanceKm: 1 })).toBe(200);
    expect(hotZoneM({ ...DEFAULT_EVAC, extractionDistanceKm: 2 })).toBe(400);
    expect([0, 1, 2].map((i) => checkpointM(DEFAULT_EVAC, i))).toEqual([750, 1500, 2250]);
  });
});
