import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { pushLine, RECOVER_LINES, SUPPORT, TIPS } from './companion';
import { STORIES } from './story';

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

const texts = () => spoken.map((x) => x[1]);
const count = (t: string) => texts().filter((x) => x === t).length;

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

describe('voz de la base (C2 0.0.107)', () => {
  const SUPPORTS = new Set<string>([...SUPPORT.gaining, ...SUPPORT.losing, ...SUPPORT.steady, ...TIPS]);

  it('parte de situación cada 3 min por defecto (también con «Rotan»); cada minuto si se elige; apagado, ninguno', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 5 });
    session.startDrill();
    session.setDrillKmh(10);
    vi.advanceTimersByTime(10_000 + 7 * 60_000);
    const parts = spoken.filter((x) => x[1].startsWith('Minuto '));
    expect(parts.map((x) => x[1].split('.')[0])).toEqual(['Minuto 3', 'Minuto 6']);
    // a los 3 min del «ya» (con la espera de la cola, como mucho 12 s), con la ventaja ganada contra la inicial
    expect(parts[0]![0]).toBeGreaterThanOrEqual(190_000);
    expect(parts[0]![0]).toBeLessThanOrEqual(202_000);
    expect(parts[0]![1]).toMatch(/^Minuto 3\. Horda a 1\.\d{3} metros: les sacaste \d+\. Faltan 4,\d kilómetros\.$/);
    session.endDrill();
    session.closeEvac();
    spoken.length = 0;
    store.setEvacConfig({ reportEveryMin: 1 });
    session.startDrill();
    vi.advanceTimersByTime(10_000 + 3 * 60_000 + 15_000);
    expect(texts().filter((x) => x.startsWith('Minuto ')).map((x) => x.split('.')[0])).toEqual(['Minuto 1', 'Minuto 2', 'Minuto 3']);
    session.endDrill();
    session.closeEvac();
    spoken.length = 0;
    store.setEvacConfig({ reportEveryMin: 0, story: 'off', support: false });
    session.startDrill();
    vi.advanceTimersByTime(10_000 + 7 * 60_000);
    // todo apagado: solo el briefing y el «ya» (la ventaja no cambia: la horda va a la par)
    expect(texts().slice(0, 2)).toEqual([expect.stringMatching(/^Simulacro de evacuación/), '¡Ya! Corré.']);
    expect(texts().length).toBe(2);
  });

  it('historia: presentación a los 20 s del «ya», cada capítulo una vez y en orden, y su final al llegar', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    const s = STORIES.vuelo;
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 1, story: 'vuelo', support: false });
    session.startDrill();
    session.setDrillKmh(14);
    vi.advanceTimersByTime(10_000 + 6 * 60_000);
    const intro = spoken.find((x) => x[1] === s.intro);
    expect(intro?.[0]).toBe(30_000);
    const told = texts().filter((x) => s.beats.some(([, b]) => b === x));
    expect(told).toEqual(s.beats.map(([, b]) => b));
    // en el tramo final (últimos 80 m de 1 km) no hay parte: solo el empujón
    expect(texts().filter((x) => x.startsWith('Minuto ')).every((x) => !/Faltan [1-8]0 metros/.test(x))).toBe(true);
    expect(texts().at(-1)).toMatch(/^Extracción completada\. 1,00 kilómetros reales\. La horda quedó a [\d.]+ metros\. /);
    expect(texts().at(-1)!.endsWith(` ${s.extracted}`)).toBe(true);
  });

  it('la historia espera el peligro: en pleno frenesí no se cuenta, y sale cuando termina', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 5, story: 'faro', support: false, reportEveryMin: 0 });
    session.startDrill();
    vi.advanceTimersByTime(25_000); // 15 s del «ya»
    session.drillFrenzy();
    vi.advanceTimersByTime(60_000);
    const frenzyEnd = spoken.findIndex((x) => x[1].includes('frenesí') && !x[1].startsWith('¡Frenesí!'));
    const intro = spoken.findIndex((x) => x[1] === STORIES.faro.intro);
    expect(frenzyEnd).toBeGreaterThan(0);
    expect(intro).toBeGreaterThan(frenzyEnd);
  });

  it('final de la historia según cómo terminó: atrapado lleva el suyo', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 16, extractionDistanceKm: 5, story: 'muestra' });
    session.startDrill();
    session.setDrillKmh(0);
    vi.advanceTimersByTime(60_000);
    expect(texts().at(-1)).toBe(`Baja en combate. La horda te alcanzó. Los kilómetros reales cuentan igual. ${STORIES.muestra.caught}`);
  });

  it('apoyo: sale solo con la radio callada 25 s y nada esperando; apagado, no hay apoyo ni alivio ni empujón', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 5 });
    session.startDrill();
    session.setDrillKmh(9);
    vi.advanceTimersByTime(10_000 + 12 * 60_000);
    const idx = spoken.map((x, i) => (SUPPORTS.has(x[1]) ? i : -1)).filter((i) => i > 0);
    expect(idx.length).toBeGreaterThanOrEqual(3);
    for (const i of idx) expect(spoken[i]![0] - spoken[i - 1]![0]).toBeGreaterThanOrEqual(25_000);
    // ninguna frase de apoyo repetida en 12 minutos
    const said = idx.map((i) => spoken[i]![1]);
    expect(new Set(said).size).toBe(said.length);
    session.endDrill();
    session.closeEvac();
    spoken.length = 0;
    store.setEvacConfig({ support: false, extractionDistanceKm: 1 });
    session.startDrill();
    session.setDrillKmh(14);
    vi.advanceTimersByTime(10_000 + 5 * 60_000);
    const pushes = [pushLine(80, 0), pushLine(80, 1)];
    expect(texts().some((x) => SUPPORTS.has(x) || pushes.includes(x) || (RECOVER_LINES as readonly string[]).includes(x))).toBe(false);
    expect(texts().at(-1)).toMatch(/^Extracción completada\./);
  });

  it('saliste del crítico: una frase de alivio; y el último empujón sin extracción caliente (con ella, no)', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 8, extractionDistanceKm: 1, story: 'off', reportEveryMin: 0 });
    session.startDrill();
    session.setDrillKmh(0);
    vi.advanceTimersByTime(10_000 + 26_000); // 100 − 2,22 × 26 ≈ 42 m: crítico
    expect(store.evacStore.get().live?.phase ?? 'CRITICAL').toBe('CRITICAL');
    session.setDrillKmh(18);
    vi.advanceTimersByTime(30_000);
    expect(texts().some((x) => (RECOVER_LINES as readonly string[]).includes(x))).toBe(true);
    vi.advanceTimersByTime(5 * 60_000);
    expect(texts()).toContain('Faltan 80 metros. Ya se escucha el rotor. Todo lo que te quede.');
    expect(texts().at(-1)).toMatch(/^Extracción completada\./);
    session.closeEvac();
    spoken.length = 0;
    store.setEvacConfig({ initialLeadMeters: 1000, hotExtraction: true });
    session.startDrill();
    session.setDrillKmh(14);
    vi.advanceTimersByTime(10_000 + 5 * 60_000);
    expect(texts()).toContain('Extracción caliente. Últimos 200 metros: la horda acelera. Dalo todo.');
    expect(texts().some((x) => x === pushLine(80, 0) || x === pushLine(80, 1))).toBe(false);
  });

  it('variantes: el mismo umbral dicho dos veces no suena igual', async () => {
    vi.setSystemTime(T0);
    const { session, store } = await mods();
    store.setEvacConfig({ initialLeadMeters: 200, hordeSpeedKmh: 8, extractionDistanceKm: 5, story: 'off', reportEveryMin: 0, support: false });
    session.startDrill();
    session.setDrillKmh(0);
    vi.advanceTimersByTime(10_000 + 50_000); // 200 − 2,22 × 50 ≈ 89 m: cruzó 100
    session.setDrillKmh(18); // vuelve a abrirse pasando 130 m (se rearma)
    vi.advanceTimersByTime(40_000);
    session.setDrillKmh(0);
    vi.advanceTimersByTime(60_000);
    const hundred = texts().filter((x) => /^(Horda a 100|Cien metros)/.test(x));
    expect(hundred).toEqual(['Horda a 100 metros. Apretá el paso.', 'Cien metros. Ya los escucho desde acá. Apretá.']);
  });

  it('«Escuchar la radio»: la presentación de la historia que toca, o un parte de ejemplo si no hay historia', async () => {
    vi.setSystemTime(T0);
    const { audio, store, settings } = await mods();
    const { DEFAULT_EVAC } = await import('./config');
    settings.setSetting('voice', false); // es una prueba: suena igual
    audio.previewBaseVoice({ ...DEFAULT_EVAC, story: 'faro' }, 0);
    audio.previewBaseVoice({ ...DEFAULT_EVAC, story: 'auto' }, 1); // «Rotan» con una evacuación anotada: la segunda
    audio.previewBaseVoice({ ...DEFAULT_EVAC, story: 'off', noRadarMode: true }, 0);
    expect(texts()).toEqual([STORIES.faro.intro, STORIES.vuelo.intro, 'Minuto 3. La horda está lejos y se está quedando. Faltan 2,4 kilómetros.']);
    expect(store.evacStore.get().live).toBeNull();
  });

  it('al recuperar la app la historia sigue donde iba: ningún capítulo se repite', async () => {
    vi.setSystemTime(T0);
    const { session, store, audio } = await mods();
    const s = STORIES.muestra;
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 1, story: 'muestra', support: false });
    session.startDrill();
    session.setDrillKmh(14);
    vi.advanceTimersByTime(10_000 + 140_000); // ~545 m: van la presentación y tres capítulos
    expect(texts()).toContain(s.beats[2]![1]);
    audio.resumeEvacSound(store.evacStore.get().live!); // lo mismo que al reabrir la app (guardado de hace ≤ 5 s)
    vi.advanceTimersByTime(4 * 60_000);
    for (const t of [s.intro, ...s.beats.map(([, b]) => b)]) expect(count(t)).toBe(1);
    expect(texts().at(-1)).toContain(s.extracted);
  });
});
