import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { DEFAULT_EVAC } from './config';

/** Lo que dice la voz de la app (en el APK, el TextToSpeech de Android). */
const spoken: [number, string][] = [];
vi.mock('@/core/audio/speech', async (orig) => ({ ...(await orig<typeof import('@/core/audio/speech')>()), say: (t: string) => spoken.push([Date.now(), t]) }));

/**
 * Integración: GPS simulado → la misma lectura de la carrera normal (un solo watchPosition) → motor → cierre solo.
 * Los módulos se importan después de armar navigator/document (la sesión se engancha a la app al cargarse).
 */
const g = globalThis as Record<string, unknown>;
const saved = { navigator: g.navigator, window: g.window, document: g.document };
let watches = 0;
let deliver: ((p: unknown) => void) | null = null;
const T0 = 1_800_000_000_000;
const M_PER_DEG = 111_195;

beforeAll(() => {
  Object.defineProperty(globalThis, 'navigator', {
    configurable: true,
    value: { geolocation: { watchPosition: (ok: (p: unknown) => void) => ((deliver = ok), ++watches), clearWatch: () => {} } },
  });
  g.window = { isSecureContext: true, addEventListener: () => {} };
  g.document = { visibilityState: 'visible', addEventListener: () => {}, removeEventListener: () => {} };
  vi.useFakeTimers();
  vi.setSystemTime(T0);
});
afterAll(() => {
  vi.useRealTimers();
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: saved.navigator });
  g.window = saved.window;
  g.document = saved.document;
});

const mods = async () => ({
  session: await import('./session'),
  store: await import('./storageAdapter'),
  run: await import('@/state/run'),
  runs: await import('@/state/runs'),
  settings: await import('@/state/settings'),
});

/** Una lectura por segundo, avanzando `mps` hacia el norte desde `m` metros. */
function stride(from: { m: number }, mps: number, secs: number, acc = 6) {
  for (let i = 0; i < secs; i++) {
    vi.advanceTimersByTime(1000);
    from.m += mps;
    deliver!({ coords: { latitude: -34.6 + from.m / M_PER_DEG, longitude: -58.4, accuracy: acc, altitude: null, speed: null }, timestamp: Date.now() });
  }
}

afterEach(async () => {
  const { session, run, store } = await mods();
  run.discardSession();
  session.closeEvac();
  store.resetEvacConfig();
});

describe('evacuación con GPS', () => {
  it('quieto en la cuenta regresiva no hay auto-pausa; más lento que la horda te atrapa: carrera cerrada y guardada sola', async () => {
    const { session, store, run, runs, settings } = await mods();
    settings.setSetting('autoPause', true);
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 16, extractionDistanceKm: 1 });
    expect(session.startEvacuation()).toBe(true);
    expect(watches).toBe(1);
    expect(run.runStore.get()).toMatchObject({ status: 'running', goal: null, intervals: null, targetPaceS: null });
    const pos = { m: 0 };
    stride(pos, 0, 12); // cuenta regresiva quieto: la auto-pausa de Ajustes no corre
    expect(run.runStore.get().status).toBe('running');
    const l0 = store.evacStore.get().live!;
    expect(l0.phase).toBe('ACTIVE');
    // el «ya» bloquea la pantalla contra toques (se libera manteniendo apretado)
    const { runLockStore } = await import('@/state/runLock');
    expect(runLockStore.get()).toBe(true);
    // 3 m/s contra 4,44 m/s: −1,44 m/s → 0 a los ~69 s, atrapado 2 s después
    stride(pos, 3, 120);
    const l = store.evacStore.get().live!;
    expect(l.phase).toBe('CAUGHT');
    const r = run.runStore.get();
    expect(r.status).toBe('finished');
    expect(r.distanceM).toBeGreaterThan(180);
    const saved = runs.runsStore.get().find((x) => x.id === run.savedRunStore.get());
    expect(saved?.distanceM).toBeCloseTo(r.distanceM, 6);
    settings.setSetting('autoPause', false);
  });

  it('el km de la carrera pasa por la cola de voz de la evacuación: espera su turno y no pisa un aviso', async () => {
    const { session, store, run } = await mods();
    store.setEvacConfig({ initialLeadMeters: 1000, hordeSpeedKmh: 8, extractionDistanceKm: 3 });
    spoken.length = 0;
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 0, 11);
    stride(pos, 5, 210); // 5 m/s: el km 1 cae a los ~200 s de la largada
    expect(run.runStore.get().distanceM).toBeGreaterThan(1000);
    const texts = spoken.map((x) => x[1]);
    expect(texts[0]).toMatch(/^Protocolo de evacuación\./);
    expect(texts[1]).toBe('¡Ya! Corré.');
    expect(texts.some((t) => t.startsWith('Kilómetro 1.'))).toBe(true);
    // entre dos frases que no son urgentes, 12 s como mínimo (la largada y el final sí cortan)
    for (let i = 2; i < spoken.length; i++) expect(spoken[i]![0] - spoken[i - 1]![0]).toBeGreaterThanOrEqual(12_000);
  });

  it('filtro: precisión de 33 m entra (35 m en evacuación); 40 m afuera', async () => {
    const { session, run } = await mods();
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 3, 3);
    const before = run.runStore.get();
    stride(pos, 3, 1, 33);
    expect(run.runStore.get().rejected.accuracy).toBe(before.rejected.accuracy);
    stride(pos, 3, 1, 40);
    expect(run.runStore.get().rejected.accuracy).toBe(before.rejected.accuracy + 1);
  });

  it('Finalizar a mitad: evacuación abortada, la carrera se guarda igual; cerrar el informe la olvida', async () => {
    const { session, store, run } = await mods();
    session.startEvacuation();
    stride({ m: 0 }, 3, 70);
    run.finishSession();
    expect(store.evacStore.get().live?.phase).toBe('ABORTED');
    expect(run.savedRunStore.get()).not.toBeNull();
    run.discardSession();
    expect(store.evacStore.get().live).toBeNull();
  });

  it('la horda avanza sin lecturas (reloj de 1 s) y en pausa táctica', async () => {
    const { session, store, run } = await mods();
    session.startEvacuation();
    stride({ m: 0 }, 0, 11);
    const g0 = store.evacStore.get().live!.gapM;
    run.pauseSession();
    vi.advanceTimersByTime(10_000);
    // a 7,5 km/h: 20,8 m en 10 s; la copia en disco va cada 5 s
    expect(g0 - store.evacStore.get().live!.gapM).toBeGreaterThan(15);
  });

  it('tras un cierre de la app vuelve con la carrera, sin perder lo recorrido ni regalarle tiempo a la horda', async () => {
    const { session, store, run } = await mods();
    session.startEvacuation();
    stride({ m: 0 }, 3, 40);
    const before = store.evacStore.get().live!;
    // la app muere (ningún reloj corre) y vuelve a los 5 min; la carrera vuelve de su copia, más vieja (60 m)
    vi.clearAllTimers();
    vi.setSystemTime(Date.now() + 300_000);
    run.runStore.set((s) => ({ ...s, distanceM: 60 }));
    session.recoverEvac();
    vi.advanceTimersByTime(1000);
    const after = store.evacStore.get().live!;
    expect(after.phase).toBe(before.phase);
    expect(after.lastM - after.baseM).toBeCloseTo(before.lastM - before.baseM, 6);
    expect(before.gapM - after.gapM).toBeLessThan(3);
  });
});

describe('cierre (Parche E): resultado, historial y deuda', () => {
  /** Disciplina mínima para preguntarle la deuda a la app (sin castigos diarios ni mínimo por día). */
  const debtNow = async () => {
    const { debtOf } = await import('@/state/debt');
    const runs = (await import('@/state/runs')).runsStore.get();
    const d = { ledger: {}, src: { profile: { startDate: '2026-01-01T03:00:00.000Z', startWeight: 90 }, runs, weights: [] } };
    const { dayKey } = await import('@/core/time/dates');
    return debtOf(d as never, dayKey());
  };
  const clearLog = async () => {
    const { store } = await mods();
    store.evacStore.set({ ...store.evacStore.get(), log: [] });
  };

  it('atrapado con deuda: el resultado queda con su carrera y la deuda entra al libro de la app (un solo «evac»)', async () => {
    const { session, store, run, runs } = await mods();
    await clearLog();
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 16, extractionDistanceKm: 2, debtOnCaught: true });
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 0, 11);
    stride(pos, 3, 120);
    const l = store.evacStore.get().live!;
    expect(l.phase).toBe('CAUGHT');
    const id = run.savedRunStore.get();
    expect(id).not.toBeNull();
    const log = store.evacStore.get().log;
    expect(log.length).toBe(1);
    const r = log[0]!;
    expect(r).toMatchObject({ outcome: 'CAUGHT', runId: id, at: l.endedAt, goalKm: 2 });
    // faltaba lo que no corrió hasta los 2 km, redondeado hacia arriba
    expect(r.debtKm).toBeCloseTo(Math.ceil((2000 - r.km * 1000) / 100) / 10, 6);
    expect(r.km).toBeGreaterThan(0.18);
    const debt = await debtNow();
    expect(debt.events.filter((e) => e.kind === 'evac')).toEqual([{ day: r.day, kind: 'evac', km: r.debtKm }]);
    expect(debt.debtKm).toBeCloseTo(r.debtKm, 6);
    // cerrar el informe olvida la evacuación en curso, no el resultado
    run.discardSession();
    expect(store.evacStore.get().log.length).toBe(1);
    // borrar la carrera del historial se lleva también su resultado y su deuda
    runs.deleteRun(id!);
    expect((await debtNow()).debtKm).toBe(0);
  });

  it('extracción: resultado sin deuda; Finalizar a mitad: abortada anotada; descartar la carrera: no se anota', async () => {
    const { session, store, run } = await mods();
    await clearLog();
    store.setEvacConfig({ initialLeadMeters: 300, hordeSpeedKmh: 8, extractionDistanceKm: 1, debtOnCaught: true });
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 0, 11);
    stride(pos, 5, 210);
    expect(store.evacStore.get().live?.phase).toBe('EXTRACTED');
    expect(store.evacStore.get().log.at(-1)).toMatchObject({ outcome: 'EXTRACTED', debtKm: 0, runId: run.savedRunStore.get() });
    run.discardSession();
    session.startEvacuation();
    stride({ m: 0 }, 3, 80);
    run.finishSession();
    expect(store.evacStore.get().log.at(-1)).toMatchObject({ outcome: 'ABORTED', debtKm: 0, runId: run.savedRunStore.get() });
    run.discardSession();
    const n = store.evacStore.get().log.length;
    session.startEvacuation();
    stride({ m: 0 }, 3, 30);
    run.discardSession();
    expect(store.evacStore.get().live).toBeNull();
    expect(store.evacStore.get().log.length).toBe(n);
  });

  it('ruta frenada por el filtro (vehículo) que se descarta: el resultado y su deuda se van con ella', async () => {
    const { session, store, run } = await mods();
    await clearLog();
    store.setEvacConfig({ initialLeadMeters: 100, hordeSpeedKmh: 16, extractionDistanceKm: 2, debtOnCaught: true });
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 0, 11);
    stride(pos, 3, 120);
    expect(store.evacStore.get().log.length).toBe(1);
    // como lo deja finishSession cuando el filtro frena la ruta: sin guardar y con el problema a la vista
    run.savedRunStore.set(null);
    run.routeIssuesStore.set(['vehicle']);
    run.discardSession();
    expect(store.evacStore.get().log).toEqual([]);
  });
});

describe('extras con GPS (Parche F)', () => {
  it('puntos de control: la voz dice las kcal reales; el resultado guarda extras, controles y muestras; sin señal no hay «Frenaste»', async () => {
    const { session, store, run } = await mods();
    store.setEvacConfig({ initialLeadMeters: 300, hordeSpeedKmh: 8, extractionDistanceKm: 1, checkpoints: true, heavyLoad: true });
    spoken.length = 0;
    session.startEvacuation();
    const pos = { m: 0 };
    stride(pos, 0, 11);
    stride(pos, 3.5, 80); // 3,5 m/s (3,15 con la carga) contra 2,22: el control del 25 % a los ~72 s
    const cp = spoken.map((x) => x[1]).find((t) => t.startsWith('Punto de control 1 de 3'));
    expect(cp).toMatch(/^Punto de control 1 de 3\. Señuelo: la horda pierde 50 metros\. Llevás \d+ kilocalorías\.$/);
    // 20 s sin lecturas (túnel): la horda sigue; quieto no es «Frenaste» porque no hay señal
    vi.advanceTimersByTime(20_000);
    expect(spoken.map((x) => x[1])).not.toContain('Frenaste. La horda no espera.');
    // vuelve la señal con los 70 m del túnel: cuentan para la ventaja (antes se perdían)
    pos.m += 70;
    stride(pos, 0, 1);
    stride(pos, 3.5, 230);
    const res = store.evacStore.get().log.at(-1)!;
    expect(res.outcome).toBe('EXTRACTED');
    expect(res.mods).toEqual(['load', 'cp']);
    expect(res.cps).toBe(3);
    expect(res.trace.length).toBeGreaterThan(20);
    expect(res.trace[0]).toEqual([0, 0, 300, 0, 0]);
    expect(res.runId).toBe(run.savedRunStore.get());
    // en las muestras: durante el túnel la ventaja cae; al volver, los 70 m (63 con la carga) la levantan
    const i = res.trace.findIndex((x, k) => k > 0 && x[1] - res.trace[k - 1]![1] >= 60);
    expect(i).toBeGreaterThan(0);
    const [a, b] = [res.trace[i - 1]!, res.trace[i]!];
    expect(b[2] - a[2]).toBeGreaterThan(63 - (8 / 3.6) * (b[0] - a[0]) - 1);
    expect(a[2]).toBeLessThan(res.trace[i - 4]![2]);
  });
});

describe('simulacro', () => {
  it('sin GPS ni carrera: a 18 km/h se llega a 1 km; nada va al historial; cerrar lo borra del disco', async () => {
    const { session, store, run, runs } = await mods();
    store.setEvacConfig({ extractionDistanceKm: 1 });
    const n = runs.runsStore.get().length;
    expect(session.startDrill()).toBe(true);
    expect(run.runStore.get().status).toBe('idle');
    vi.advanceTimersByTime(11_000);
    expect((await import('@/state/runLock')).runLockStore.get()).toBe(false); // el simulacro no bloquea
    session.setDrillKmh(18);
    vi.advanceTimersByTime(200_000 + 2000);
    expect(store.evacStore.get().live?.phase).toBe('EXTRACTED');
    expect(runs.runsStore.get().length).toBe(n);
    session.closeEvac();
    expect(store.evacStore.get().live).toBeNull();
  });
  it('quieto: atrapado; terminar a mano lo aborta', async () => {
    const { session, store } = await mods();
    store.setEvacConfig({ ...DEFAULT_EVAC, initialLeadMeters: 100 });
    session.startDrill();
    session.setDrillKmh(0);
    vi.advanceTimersByTime(10_000 + 50_000 + 1000);
    expect(store.evacStore.get().live?.phase).toBe('CAUGHT');
    session.closeEvac();
    session.startDrill();
    session.endDrill();
    expect(store.evacStore.get().live?.phase).toBe('ABORTED');
  });
});
