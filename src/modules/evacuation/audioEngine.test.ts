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
});
