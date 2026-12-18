import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';

/**
 * Audio de la evacuación de punta a punta con el simulacro: qué se dice, cuándo y con qué vibración. La voz, los
 * pitidos y la vibración son los de la app (acá espiados); sin navegador no hay AudioContext, así que además se
 * prueba el respaldo: en crítico la vibración insiste.
 */
const spoken: [number, string][] = [];
const buzzed: [number, string][] = [];
const beeps: [number, number][] = [];
const T0 = 1_800_000_000_000;

vi.mock('@/core/audio/speech', async (orig) => ({ ...(await orig<typeof import('@/core/audio/speech')>()), say: (t: string) => spoken.push([Date.now() - T0, t]) }));
vi.mock('@/core/audio/beep', async (orig) => ({ ...(await orig<typeof import('@/core/audio/beep')>()), beep: (f: number) => beeps.push([Date.now() - T0, f]) }));
vi.mock('@/state/feedback', async (orig) => ({
  ...(await orig<typeof import('@/state/feedback')>()),
  buzz: (ev: string) => (buzzed.push([Date.now() - T0, ev]), []),
}));

beforeAll(() => {
  vi.useFakeTimers();
});
afterEach(async () => {
  const { session, store, settings } = await mods();
  session.endDrill();
  session.closeEvac();
  store.resetEvacConfig();
  settings.setSetting('voice', true);
  spoken.length = 0;
  buzzed.length = 0;
  beeps.length = 0;
});

const mods = async () => ({
  session: await import('./session'),
  store: await import('./storageAdapter'),
  audio: await import('./audioEngine'),
  settings: await import('@/state/settings'),
});

describe('audio de la evacuación (simulacro)', () => {
  it('briefing en el toque, cuenta 3-2-1, «ya», avisos de la horda con 12 s de pausa y final sin esperar', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 16, extractionDistanceKm: 5 });
    expect(session.startDrill()).toBe(true);
    session.setDrillKmh(0); // quieto: la horda (4,44 m/s) cierra 100 m en 22,5 s
    expect(spoken).toEqual([[0, 'Simulacro de evacuación. Horda a 100 metros, a 16 kilómetros por hora. Helicóptero a 5 kilómetros. Guardá el teléfono.']]);
    vi.advanceTimersByTime(60_000);
    const texts = spoken.map((x) => x[1]);
    expect(texts[1]).toBe('¡Ya! Corré.');
    expect(spoken[1]![0]).toBe(10_000);
    // el 100 esperó la pausa y lo reemplazó el 50 (lo más fresco); el «frenaste» venció esperando turno
    expect(texts[2]).toBe('Horda a 50 metros. Crítico. Corré.');
    expect(spoken[2]![0]).toBe(22_000);
    expect(texts.at(-1)).toMatch(/^Baja en combate\./);
    expect(texts).not.toContain('Frenaste. La horda no espera.');
    // entre avisos (no urgentes) nunca menos de 12 s
    for (let i = 2; i < spoken.length - 1; i++) expect(spoken[i]![0] - spoken[i - 1]![0]).toBeGreaterThanOrEqual(12_000);
    // pitidos: 3, 2, 1 y el «ya» más agudo
    expect(beeps.map((b) => b[1])).toEqual([880, 880, 880, 1320]);
    // vibración: largada, cercanía (100), crítico al cruzar 50 (sin doble aviso), insistencia sin audio, atrapado
    const evs = buzzed.map((b) => b[1]);
    expect(evs[0]).toBe('evacGo');
    expect(evs[1]).toBe('evacNear');
    expect(evs[2]).toBe('evacCritical');
    expect(evs.filter((e) => e === 'evacCritical').length).toBeGreaterThanOrEqual(2);
    expect(evs.at(-1)).toBe('evacCaught');
  });

  it('frenado en plena fuga: «Frenaste» cuando la velocidad cae y se sostiene 4 s (no en la largada)', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 5 });
    session.startDrill();
    session.setDrillKmh(12);
    vi.advanceTimersByTime(40_000);
    expect(spoken.map((x) => x[1])).not.toContain('Frenaste. La horda no espera.');
    session.setDrillKmh(0);
    // la velocidad es un promedio móvil (5 s): baja de 0,5 m/s a los ~10 s, y 4 s después se avisa
    vi.advanceTimersByTime(10_000);
    expect(spoken.at(-1)![1]).not.toBe('Frenaste. La horda no espera.');
    vi.advanceTimersByTime(6_000);
    expect(spoken.at(-1)![1]).toBe('Frenaste. La horda no espera.');
    // un solo aviso por frenada
    vi.advanceTimersByTime(30_000);
    expect(spoken.filter((x) => x[1].startsWith('Frenaste')).length).toBe(1);
  });

  it('las frases de la carrera esperan su turno detrás de los avisos; con la voz apagada no se dice nada', async () => {
    vi.setSystemTime(T0);
    const { session, store, audio, settings } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, extractionDistanceKm: 5 });
    session.startDrill();
    vi.advanceTimersByTime(11_000); // «ya» a los 10 s
    audio.queueRunLine('Kilómetro 1.');
    expect(spoken.at(-1)![1]).toBe('¡Ya! Corré.');
    vi.advanceTimersByTime(12_000);
    expect(spoken.at(-1)).toEqual([22_000, 'Kilómetro 1.']);
    session.endDrill();
    expect(spoken.at(-1)![1]).toBe('Simulacro terminado.');
    spoken.length = 0;
    settings.setSetting('voice', false);
    session.closeEvac();
    session.startDrill();
    vi.advanceTimersByTime(15_000);
    expect(spoken).toEqual([]);
    expect(buzzed.map((b) => b[1])).toContain('evacGo');
  });

  it('extras: punto de control (sin kcal en simulacro), frenesí a mano y extracción caliente con su frase y su vibración', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    // 1 km: controles a 250, 500 y 750 m; zona caliente en los últimos 200 m
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 1, checkpoints: true, hotExtraction: true });
    session.startDrill();
    session.setDrillKmh(12); // 3,33 m/s: el primer control a los ~75 s del «ya»
    vi.advanceTimersByTime(90_000);
    const t1 = spoken.find((x) => x[1].startsWith('Punto de control 1'));
    expect(t1?.[1]).toBe('Punto de control 1 de 3. Señuelo: la horda pierde 50 metros.');
    expect(buzzed.map((b) => b[1])).toContain('evacCheckpoint');
    session.drillFrenzy();
    vi.advanceTimersByTime(13_000);
    expect(spoken.map((x) => x[1])).toContain('¡Frenesí! La horda acelera. Aguantá 40 segundos.');
    expect(buzzed.map((b) => b[1])).toContain('evacSurge');
    vi.advanceTimersByTime(60_000);
    expect(spoken.map((x) => x[1])).toContain('Fin del frenesí. La horda vuelve a su ritmo.');
    vi.advanceTimersByTime(200_000);
    const texts = spoken.map((x) => x[1]);
    expect(texts).toContain('Punto de control 3 de 3. Señuelo: la horda pierde 50 metros.');
    expect(texts).toContain('Extracción caliente. Últimos 200 metros: la horda acelera. Dalo todo.');
    expect(texts.at(-1)).toMatch(/^Extracción completada\./);
    expect(buzzed.filter((b) => b[1] === 'evacSurge').length).toBe(2);
    // entre avisos no urgentes, nunca menos de 12 s
    for (let i = 2; i < spoken.length - 1; i++) expect(spoken[i]![0] - spoken[i - 1]![0]).toBeGreaterThanOrEqual(12_000);
  });

  it('corte de GPS (panel de prueba): quieto no es frenado; la horda sigue y al volver la señal los metros del corte cuentan', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 5 });
    session.startDrill();
    session.setDrillKmh(10);
    vi.advanceTimersByTime(30_000); // 20 s después del «ya»
    session.drillGpsLoss(20);
    vi.advanceTimersByTime(30_000);
    // 20 s sin avance: el promedio de velocidad cae a cero, pero sin señal no se dice «Frenaste»
    expect(spoken.map((x) => x[1])).not.toContain('Frenaste. La horda no espera.');
    vi.advanceTimersByTime(10_000);
    session.endDrill();
    const l = store.evacStore.get().live!;
    expect(l.phase).toBe('ABORTED');
    const at = (t: number) => l.trace.find((x) => x[0] === t)!;
    // durante el corte la ventaja baja al ritmo de la horda (2,22 m/s) y tu velocidad cae
    expect(at(20)[2] - at(35)[2]).toBeGreaterThanOrEqual(Math.floor((8 / 3.6) * 15) - 1);
    expect(at(35)[3]).toBeLessThan(at(20)[3]);
    // al volver, los 20 s de metros llegan juntos: al final, como si no hubiera habido corte (60 s a +0,56 m/s)
    expect(l.gapM).toBeCloseTo(1000 + ((10 - 8) / 3.6) * 60, 0);
  });
});
