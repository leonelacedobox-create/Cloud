import { buzz } from './feedback';
import { kmMark, markPhrase } from '@/core/run/countdown';
import { beep, unlockAudio } from '@/core/audio/beep';
import { say } from '@/core/audio/speech';
import { kmAnnouncement, lapAnnouncement } from '@/core/run/announce';
import { lapRows } from '@/core/run/laps';
import { detect, newDetector, type Detector } from '@/core/run/autopause';
import { computeSplits } from '@/core/run/splits';
import { addFix, elapsedMs, finishRun, initialRun, markLap, pauseRun, resumeRun, startRun, type RunState } from '@/core/run/engine';
import { BAND_LABEL, COOPER_MS, TEST_GOAL, TEST_SHORT, testDelta, testHistory, testMark, testResult, vo2Band } from '@/core/training/fitnessTest';
import type { GeoFix } from '@/core/gps/types';
import type { FilterConfig } from '@/core/gps/filter';
import { createStore } from '@/core/store/store';
import { uid } from '@/core/id';
import { buildRecord } from '@/core/run/record';
import { gpsQuality, planRecovery, serializeActive } from '@/core/run/persist';
import { flushAllStores } from '@/core/storage/persisted';
import { vaultDel, vaultGet, vaultKeys, vaultPut } from '@/core/storage/vault';
import { BLOCKING, checkRoute, gapMsOf, type RouteIssue } from '@/core/run/routeCheck';
import { maxSpeed } from '@/core/run/summary';
import { STORAGE_KEYS } from '@/config/app';
import { getLocalStorage } from '@/core/storage/localStore';
import { profileStore } from './profile';
import { currentWeight } from './mission';
import { notify } from './notify';
import { MIN_SAVE_M, MIN_SAVE_MS, runsStore, saveRun } from './runs';
import { parseRecord, type RunRecord } from '@/core/run/record';
import { weightsStore } from './weights';
import { acquireGps, gpsStore, onFix } from './gps';
import { NO_LOSS, watchSignal, type SignalWatch } from '@/core/run/signalAlert';
import { settingsStore } from './settings';
import { phrasesStore, poolFor } from './phrases';
import { dec, int } from '@/core/format/number';

/** Carrera en curso (memoria). Vive fuera de los componentes: cambiar de pestaña no la corta. */
export const runStore = createStore<RunState>(initialRun());
/** id del registro guardado de la última carrera finalizada (null = no se guardó). */
export const savedRunStore = createStore<string | null>(null);
/** Problemas de la ruta recién terminada (ruta corta, vehículo, huecos, calidad). */
export const routeIssuesStore = createStore<RouteIssue[]>([]);

/** Carrera recuperada tras un cierre inesperado: cuándo fue el último guardado (null: no hubo recuperación). */
interface RecoveredInfo {
  savedAt: number | null;
  at: number;
}
export const recoveredStore = createStore<RecoveredInfo | null>(null);

// ── Persistencia de la carrera en curso (anti-cierre) ──
const PERSIST_EVERY_MS = 15_000;
let lastPersist = 0;
/** Copia en IndexedDB si localStorage se llena (la carrera no puede depender de la cuota). */
const VAULT_ACTIVE = 'run:active';
let mirrored = false;
let quotaWarned = false;
/** Informe con la ruta frenada por el filtro: se guarda hasta que decidas (guardar igual o descartar). */
let pendingReview = false;

function writeActive(str: string) {
  const ls = getLocalStorage();
  try {
    if (!ls) throw new Error('sin localStorage');
    ls.setItem(STORAGE_KEYS.activeRun, str);
    if (mirrored) {
      mirrored = false;
      void vaultDel(VAULT_ACTIVE);
    }
  } catch {
    // cuota llena o almacenamiento bloqueado: la copia va a IndexedDB, y la vieja de localStorage se borra (si no, al
    // abrir se recuperaría esa, desactualizada, en lugar de la buena)
    try {
      ls?.removeItem(STORAGE_KEYS.activeRun);
    } catch {
      /* ignorar */
    }
    mirrored = true;
    void vaultPut(VAULT_ACTIVE, str);
    if (!quotaWarned) {
      quotaWarned = true;
      notify({ log: true, tone: 'alert', title: 'Memoria llena: la carrera se guarda aparte', body: 'Sigue a salvo. Después liberá espacio en Ajustes → Almacenamiento.' });
    }
  }
}

function clearActive() {
  try {
    getLocalStorage()?.removeItem(STORAGE_KEYS.activeRun);
  } catch {
    /* ignorar */
  }
  if (mirrored) {
    mirrored = false;
    void vaultDel(VAULT_ACTIVE);
  }
}

function persistActive(force = false) {
  const s = runStore.get();
  const now = Date.now();
  if (s.status === 'running' || s.status === 'paused') {
    if (!force && now - lastPersist < PERSIST_EVERY_MS) return;
    writeActive(serializeActive(s, now));
    lastPersist = now;
  } else if (s.status === 'finished' && pendingReview) writeActive(serializeActive(s, now, { review: true }));
  else clearActive();
}

const fmtHm = (ms: number) => new Date(ms).toLocaleString('es-AR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false });

/**
 * Pone en pantalla lo recuperado. Devuelve true si hay que mostrar la pestaña de carrera (para seguir, o para el
 * informe pendiente); una carrera olvidada hace horas se cierra y se guarda sola, con aviso.
 */
function applyRecovery(raw: string | null, now: number): boolean {
  const plan = planRecovery(raw, now);
  if (!plan) {
    clearActive();
    return false;
  }
  if (plan.kind === 'resume') {
    runStore.set(plan.state);
    recoveredStore.set({ savedAt: plan.savedAt, at: now });
    attach();
    return true;
  }
  runStore.set(plan.state);
  const issues = routeIssuesOf(plan.state);
  routeIssuesStore.set(issues);
  savedRunStore.set(null);
  if (plan.kind === 'review' || issues.some((i) => BLOCKING.includes(i))) {
    pendingReview = true;
    persistActive(true);
    return true;
  }
  // Cerrada sola: queda en el historial y la pestaña no se impone.
  const rec = saveFinished(plan.state);
  notify(
    rec
      ? { log: true, tone: 'active', title: `Carrera sin cerrar: guardada · ${dec(rec.distanceM / 1000, 2)} km`, body: `Quedó abierta desde el ${fmtHm(plan.savedAt)}. Se cerró en el último guardado.` }
      : { log: true, tone: 'alert', title: 'Carrera sin cerrar: muy corta, no se guardó', body: `Quedó abierta desde el ${fmtHm(plan.savedAt)}.` },
  );
  runStore.set(initialRun());
  routeIssuesStore.set([]);
  settle(rec);
  return false;
}

/** Llamar al arrancar la app: si había una carrera viva, vuelve en pausa. */
export function recoverActiveRun(now = Date.now()): boolean {
  let raw: string | null = null;
  try {
    raw = getLocalStorage()?.getItem(STORAGE_KEYS.activeRun) ?? null;
  } catch {
    raw = null;
  }
  return applyRecovery(raw, now);
}

/** Segunda vuelta, asíncrona: la copia de IndexedDB (cuando localStorage estaba lleno). */
export async function recoverFromVault(now = Date.now()): Promise<boolean> {
  if (runStore.get().status !== 'idle') return false;
  const raw = await vaultGet<string>(VAULT_ACTIVE);
  if (typeof raw !== 'string') return false;
  mirrored = true; // si no se recupera, clearActive la borra
  return applyRecovery(raw, now);
}

if (typeof document !== 'undefined') {
  // Al ocultar la app (bloqueo de pantalla / cambio de app) se guarda sí o sí.
  document.addEventListener('visibilitychange', () => document.visibilityState === 'hidden' && persistActive(true));
  window.addEventListener('pagehide', () => persistActive(true));
}

export function bodyKg(): number {
  const p = profileStore.get();
  return p ? currentWeight(p, weightsStore.get()) : 80;
}

let releaseGps: (() => void) | null = null;
let unsubFix: (() => void) | null = null;
let detector: Detector = newDetector();

/**
 * Add-on que corre sobre la carrera (Protocolo de Evacuación, C2 0.0.101): el mismo GPS y la misma carrera (los km
 * reales van al historial como siempre), con su propio filtro de lecturas, sin auto-pausa y con aviso después de cada
 * lectura. Uno a la vez; se suelta al finalizar o descartar la carrera.
 */
export interface RunAddon {
  filter: (f: GeoFix, s: RunState) => FilterConfig;
  /** la auto-pausa de Ajustes no corre (la horda no espera) */
  noAutoPause: boolean;
  afterFix: () => void;
  /** las frases de la carrera (km, vuelta, señal) pasan por la cola de voz del add-on en vez de pisar sus avisos */
  say?: (text: string) => void;
}
let addon: RunAddon | null = null;
/** Voz de la carrera: con add-on, por su cola; sin add-on, directo (igual que siempre). */
const speak = (text: string) => (addon?.say ? addon.say(text) : say(text));
/** Para volver a enganchar el add-on a una carrera recuperada tras un cierre. */
export const setRunAddon = (a: RunAddon | null) => {
  addon = a;
};

function handleFix(f: GeoFix) {
  const s = runStore.get();
  if (!addon?.noAutoPause && settingsStore.get().autoPause && (s.status === 'running' || (s.status === 'paused' && s.autoPaused))) {
    const r = detect(detector, f, s.status === 'running' ? 'running' : 'auto');
    detector = r.d;
    if (r.action?.type === 'pause') runStore.set((x) => pauseRun(x, r.action!.at, true));
    else if (r.action?.type === 'resume') runStore.set((x) => resumeRun(x, r.action!.at));
  }
  const before = runStore.get().distanceM;
  runStore.set((x) => addFix(x, f, addon?.filter(f, x)));
  const after = runStore.get();
  if (checkTest(Date.now())) return;
  if (Math.floor(after.distanceM / 1000) > Math.floor(before / 1000)) {
    announceKm(after);
    persistActive(true);
  } else persistActive();
  addon?.afterFix();
}

/** Aviso por km: pitido + vibración + voz (según preferencias). */
function announceKm(s: RunState) {
  const splits = computeSplits(s.points);
  const last = splits[splits.length - 1];
  if (!last) return;
  const st = settingsStore.get();
  if (st.beep) beep(1046, 110, 2);
  buzz('km');
  // Promedio de los km anteriores (para decir si aflojaste).
  const prev = splits[splits.length - 2];
  const prevAvg = prev ? prev.atMs / 1000 / prev.km : null;
  const mark = s.goal?.type === 'distance' ? kmMark(s.goal.value, last.km) : null;
  if (st.voice) {
    const ph = phrasesStore.get();
    speak(kmAnnouncement(last, prevAvg, { slow: poolFor(ph, 'slow'), fast: poolFor(ph, 'fast') }) + (mark !== null ? ` ${markPhrase(mark)}` : ''));
  }
}

/** Prueba de esfuerzo: corta sola en el km (por GPS) o a las 12:00 justas de tiempo activo. */
function checkTest(now: number): boolean {
  const s = runStore.get();
  if (s.status !== 'running' || !s.test) return false;
  if (s.test === 'km1' && s.distanceM >= 1000) {
    finishSession(now);
    return true;
  }
  if (s.test === 'cooper12' && elapsedMs(s, now) >= COOPER_MS) {
    finishSession(s.resumedAt !== null ? s.resumedAt + (COOPER_MS - s.activeMs) : now);
    return true;
  }
  return false;
}
let testTick: ReturnType<typeof setInterval> | null = null;

// ── Aviso de señal perdida en plena carrera (voz + vibración, una vez por corte; y al volver) ──
let signal: SignalWatch = NO_LOSS;
let signalTick: ReturnType<typeof setInterval> | null = null;
function checkSignal(now = Date.now()): 'lost' | 'back' | null {
  const s = runStore.get();
  if (s.intervals) return null; // por tiempo: el GPS no cuenta
  const g = gpsStore.get();
  const r = watchSignal(signal, { now, lastFixT: g.last?.t ?? null, blocked: g.status === 'denied' || g.status === 'unavailable', running: s.status === 'running' });
  signal = r.w;
  if (!r.event) return null;
  const st = settingsStore.get();
  if (r.event === 'lost') {
    buzz('gpsLost');
    if (st.voice) speak(g.status === 'denied' ? 'Permiso de ubicación quitado. La distancia no suma.' : g.status === 'unavailable' ? 'Ubicación del teléfono apagada. La distancia no suma.' : 'Señal GPS perdida. La distancia no suma.');
    else if (st.beep) beep(440, 400, 2);
  } else if (st.voice) speak('Señal recuperada.');
  return r.event;
}

function attach() {
  releaseGps ??= acquireGps();
  unsubFix ??= onFix(handleFix);
  signalTick ??= setInterval(() => checkSignal(), 2000);
  armTest();
}

/** Reloj de la prueba: sólo si hay una en curso (no gasta en carreras comunes). */
function armTest() {
  if (runStore.get().test) testTick ??= setInterval(() => checkTest(Date.now()), 250);
}

function detach() {
  unsubFix?.();
  unsubFix = null;
  releaseGps?.();
  releaseGps = null;
  if (testTick) clearInterval(testTick);
  testTick = null;
  if (signalTick) clearInterval(signalTick);
  signalTick = null;
  signal = NO_LOSS;
}

/** Aviso al cerrar una prueba: marca, VO₂máx estimado y contra la anterior. */
function announceTest(id: string) {
  const rec = runsStore.get().find((r) => r.id === id);
  const t = rec && testResult(rec);
  if (!t) return;
  const st = settingsStore.get();
  if (!t.valid) {
    notify({ log: true, tone: 'alert', title: `Prueba ${TEST_SHORT[t.kind]} incompleta: no cuenta`, body: `${t.why ?? ''} La carrera sí quedó guardada.` });
    if (st.voice) say('Prueba incompleta. No cuenta.');
    return;
  }
  const prev = testHistory(runsStore.get(), t.kind).filter((x) => x.runId !== t.runId).at(-1);
  const d = testDelta(t, prev);
  const vs = d
    ? t.kind === 'km1'
      ? d.gain >= 0
        ? ` ${d.gain} s mejor que la anterior.`
        : ` ${-d.gain} s peor que la anterior.`
      : d.gain >= 0
        ? ` ${d.gain} m más que la anterior.`
        : ` ${-d.gain} m menos que la anterior.`
    : ' Primera prueba: esta es tu base.';
  notify({ log: true, tone: d && d.gain < 0 ? 'alert' : 'ok', title: `Prueba ${TEST_SHORT[t.kind]}: ${testMark(t)}`, body: `VO₂máx ≈ ${dec(t.vo2, 0)} · ${BAND_LABEL[vo2Band(t.vo2)]}.${vs}` });
  if (st.beep) beep(880, 400, 1);
  if (st.voice) say(`Prueba terminada. ${t.kind === 'km1' ? `Un kilómetro en ${Math.floor(Math.round(t.timeMs / 1000) / 60)} minutos ${Math.round(t.timeMs / 1000) % 60} segundos` : `${t.distanceM} metros en doce minutos`}. ${vs.trim()}`);
}

/** `withAddon`: carrera libre (sin objetivo, intervalos ni prueba) con el add-on enganchado. */
export function startSession(now = Date.now(), withAddon: RunAddon | null = null) {
  unlockAudio();
  addon = withAddon;
  pendingReview = false; // una carrera nueva descarta el informe que esperaba decisión
  recoveredStore.set(null);
  attach();
  detector = newDetector();
  const st = settingsStore.get();
  const meta = withAddon
    ? {}
    : st.runMode === 'intervals'
      ? { intervals: st.intervals }
      : st.runMode === 'test'
        ? { goal: TEST_GOAL[st.testKind], test: st.testKind }
        : { goal: st.goal, targetPaceS: st.targetPaceS };
  runStore.set((s) => startRun(s.status === 'finished' ? initialRun() : s, now, meta));
  armTest();
  persistActive(true);
  if (!withAddon && st.runMode === 'test' && st.voice) say(st.testKind === 'km1' ? 'Prueba de un kilómetro. A fondo. Corta sola al llegar.' : 'Prueba de doce minutos. A fondo hasta el final.');
}

export function pauseSession(now = Date.now()) {
  runStore.set((s) => pauseRun(s, now));
  persistActive(true);
}
/** Vuelta manual: marca, pitido y voz con el tiempo y ritmo de la vuelta. */
export function lapSession(now = Date.now()): boolean {
  const before = runStore.get();
  runStore.set((s) => markLap(s, now));
  const after = runStore.get();
  if (after === before) return false;
  persistActive(true);
  const row = lapRows(after.laps).at(-1)!;
  const st = settingsStore.get();
  if (st.beep) beep(1175, 90, 1);
  buzz('lap');
  if (st.voice) speak(lapAnnouncement(row.n, row.ms, row.paceS));
  return true;
}

export function resumeSession(now = Date.now()) {
  detector = newDetector();
  recoveredStore.set(null);
  runStore.set((s) => resumeRun(s, now));
  persistActive(true);
}

const routeIssuesOf = (s: RunState): RouteIssue[] =>
  checkRoute({ distanceM: s.distanceM, activeMs: s.activeMs, maxSpeedMs: maxSpeed(s.points), gapMs: gapMsOf(s.points), quality: gpsQuality(s), intervals: !!s.intervals });

/** Guarda una carrera terminada si llega al mínimo, y la deja escrita en disco ya (no en la escritura diferida). */
function saveFinished(s: RunState): RunRecord | null {
  if (s.distanceM < MIN_SAVE_M && s.activeMs < MIN_SAVE_MS) return null;
  const rec = buildRecord(s, bodyKg(), uid());
  saveRun(rec);
  flushAllStores();
  return rec;
}

/** Registros que no entraron en localStorage (cuota llena): esperan en IndexedDB hasta poder pasar al historial. */
const VAULT_UNSAVED = 'run:unsaved:';

/**
 * Cierra el ciclo de guardado: con el registro ya en disco, recién ahí se borra la copia de la carrera en curso. Si
 * el historial no se pudo escribir, el registro va primero a IndexedDB y la copia se borra cuando eso termina.
 */
function settle(rec: RunRecord | null) {
  if (rec && runsStore.lastError()) {
    void vaultPut(VAULT_UNSAVED + rec.id, rec).then((ok) => ok && persistActive(true));
    notify({ log: true, tone: 'alert', title: 'Memoria llena: la carrera quedó aparte', body: 'Pasa al historial sola cuando haya espacio. Liberá en Ajustes → Almacenamiento.' });
    return;
  }
  persistActive(true);
}

/** Al arrancar: pasa al historial los registros que esperaban en IndexedDB (sin duplicar si ya están). */
export async function rescueUnsavedRuns(): Promise<number> {
  const keys = (await vaultKeys()).filter((k) => k.startsWith(VAULT_UNSAVED));
  if (!keys.length) return 0;
  let n = 0;
  for (const k of keys) {
    const rec = parseRecord(await vaultGet<unknown>(k));
    if (!rec) {
      await vaultDel(k);
      continue;
    }
    // mismo id o mismo arranque (una carrera cerrada dos veces por un corte en el medio): ya está
    if (!runsStore.get().some((x) => x.id === rec.id || x.startedAt === rec.startedAt)) {
      saveRun(rec);
      n++;
    }
  }
  flushAllStores();
  if (runsStore.lastError()) return 0; // sigue sin espacio: quedan esperando
  for (const k of keys) await vaultDel(k);
  if (n) notify({ log: true, tone: 'ok', title: `${n === 1 ? 'Carrera rescatada' : `${n} carreras rescatadas`} al historial`, body: n === 1 ? 'Estaba aparte por falta de espacio.' : 'Estaban aparte por falta de espacio.' });
  return n;
}

/**
 * Finaliza y GUARDA automáticamente: nunca se pierde una carrera. Orden: primero el registro queda escrito en disco,
 * recién después se borra la copia de la carrera en curso (si la app muere en el medio, se recupera al abrir).
 */
export function finishSession(now = Date.now()) {
  runStore.set((s) => finishRun(s, now));
  addon = null;
  detach();
  recoveredStore.set(null);
  const s = runStore.get();
  const issues = routeIssuesOf(s);
  routeIssuesStore.set(issues);
  if (issues.some((i) => BLOCKING.includes(i))) {
    // En vehículo no se suma nada solo: inflaría kcal y récords. Se guarda sólo si lo confirmás (y el informe espera).
    savedRunStore.set(null);
    pendingReview = true;
    persistActive(true);
    notify({ log: true, tone: 'alert', title: 'Ruta sospechosa: no se guardó', body: 'Velocidad de vehículo. Revisala en el informe.' });
    return;
  }
  const rec = saveFinished(s);
  pendingReview = false;
  settle(rec);
  if (rec) {
    savedRunStore.set(rec.id);
    notify({ log: true, tone: 'ok', title: `Carrera guardada · ${dec(rec.distanceM / 1000, 2)} km`, body: `+${int(rec.kcal)} kcal al presupuesto de hoy` });
    if (rec.test) announceTest(rec.id);
  } else {
    savedRunStore.set(null);
    notify({ tone: 'alert', title: 'Muy corta: no se guardó', body: `Mínimo ${MIN_SAVE_M} m o ${MIN_SAVE_MS / 1000} s` });
  }
}

/** «Guardar igual» una ruta que el filtro frenó. */
export function forceSaveSession(): string | null {
  const s = runStore.get();
  if (s.status !== 'finished' || savedRunStore.get()) return savedRunStore.get();
  const rec = buildRecord(s, bodyKg(), uid());
  saveRun({ ...rec, reviewed: true });
  flushAllStores();
  savedRunStore.set(rec.id);
  pendingReview = false;
  settle(rec);
  notify({ log: true, tone: 'active', title: `Guardada a mano · ${dec(rec.distanceM / 1000, 2)} km`, body: `+${int(rec.kcal)} kcal al presupuesto de hoy` });
  return rec.id;
}

export function discardSession() {
  routeIssuesStore.set([]);
  addon = null;
  detach();
  recoveredStore.set(null);
  savedRunStore.set(null);
  pendingReview = false;
  runStore.set(initialRun());
  persistActive(true);
}
