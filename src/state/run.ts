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
import { createStore } from '@/core/store/store';
import { uid } from '@/core/id';
import { buildRecord } from '@/core/run/record';
import { gpsQuality, restoreActive, serializeActive } from '@/core/run/persist';
import { BLOCKING, checkRoute, gapMsOf, type RouteIssue } from '@/core/run/routeCheck';
import { maxSpeed } from '@/core/run/summary';
import { STORAGE_KEYS } from '@/config/app';
import { getLocalStorage } from '@/core/storage/localStore';
import { profileStore } from './profile';
import { currentWeight } from './mission';
import { notify } from './notify';
import { MIN_SAVE_M, MIN_SAVE_MS, runsStore, saveRun } from './runs';
import { weightsStore } from './weights';
import { acquireGps, gpsStore, onFix } from './gps';
import { NO_LOSS, watchSignal, type SignalWatch } from '@/core/run/signalAlert';
import { settingsStore } from './settings';
import { phrasesStore, poolFor } from './phrases';

/** Carrera en curso (memoria). Vive fuera de los componentes: cambiar de pestaña no la corta. */
export const runStore = createStore<RunState>(initialRun());
/** id del registro guardado de la última carrera finalizada (null = no se guardó). */
export const savedRunStore = createStore<string | null>(null);
/** Problemas de la ruta recién terminada (ruta corta, vehículo, huecos, calidad). */
export const routeIssuesStore = createStore<RouteIssue[]>([]);

/** true si la carrera actual fue recuperada tras un cierre inesperado. */
export const recoveredStore = createStore(false);

// ── Persistencia de la carrera en curso (anti-cierre) ──
const PERSIST_EVERY_MS = 15_000;
let lastPersist = 0;

function persistActive(force = false) {
  const s = runStore.get();
  const ls = getLocalStorage();
  if (!ls) return;
  const now = Date.now();
  try {
    if (s.status === 'running' || s.status === 'paused') {
      if (!force && now - lastPersist < PERSIST_EVERY_MS) return;
      ls.setItem(STORAGE_KEYS.activeRun, serializeActive(s, now));
      lastPersist = now;
    } else ls.removeItem(STORAGE_KEYS.activeRun);
  } catch {
    /* cuota llena: la carrera sigue en memoria */
  }
}

/** Llamar al arrancar la app: si había una carrera viva, vuelve en pausa. */
export function recoverActiveRun(): boolean {
  const ls = getLocalStorage();
  const r = restoreActive(ls?.getItem(STORAGE_KEYS.activeRun) ?? null, Date.now());
  if (!r) {
    try {
      ls?.removeItem(STORAGE_KEYS.activeRun);
    } catch {
      /* ignorar */
    }
    return false;
  }
  runStore.set(r);
  recoveredStore.set(true);
  attach();
  return true;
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

function handleFix(f: GeoFix) {
  const s = runStore.get();
  if (settingsStore.get().autoPause && (s.status === 'running' || (s.status === 'paused' && s.autoPaused))) {
    const r = detect(detector, f, s.status === 'running' ? 'running' : 'auto');
    detector = r.d;
    if (r.action?.type === 'pause') runStore.set((x) => pauseRun(x, r.action!.at, true));
    else if (r.action?.type === 'resume') runStore.set((x) => resumeRun(x, r.action!.at));
  }
  const before = runStore.get().distanceM;
  runStore.set((x) => addFix(x, f));
  const after = runStore.get();
  if (checkTest(Date.now())) return;
  if (Math.floor(after.distanceM / 1000) > Math.floor(before / 1000)) {
    announceKm(after);
    persistActive(true);
  } else persistActive();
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
    say(kmAnnouncement(last, prevAvg, { slow: poolFor(ph, 'slow'), fast: poolFor(ph, 'fast') }) + (mark !== null ? ` ${markPhrase(mark)}` : ''));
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
export function checkSignal(now = Date.now()): 'lost' | 'back' | null {
  const s = runStore.get();
  if (s.intervals) return null; // por tiempo: el GPS no cuenta
  const g = gpsStore.get();
  const r = watchSignal(signal, { now, lastFixT: g.last?.t ?? null, blocked: g.status === 'denied' || g.status === 'unavailable', running: s.status === 'running' });
  signal = r.w;
  if (!r.event) return null;
  const st = settingsStore.get();
  if (r.event === 'lost') {
    buzz('gpsLost');
    if (st.voice) say(g.status === 'denied' ? 'Permiso de ubicación quitado. La distancia no suma.' : g.status === 'unavailable' ? 'Ubicación del teléfono apagada. La distancia no suma.' : 'Señal GPS perdida. La distancia no suma.');
    else if (st.beep) beep(440, 400, 2);
  } else if (st.voice) say('Señal recuperada.');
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
  notify({ log: true, tone: d && d.gain < 0 ? 'alert' : 'ok', title: `Prueba ${TEST_SHORT[t.kind]}: ${testMark(t)}`, body: `VO₂máx ≈ ${t.vo2.toFixed(0)} · ${BAND_LABEL[vo2Band(t.vo2)]}.${vs}` });
  if (st.beep) beep(880, 400, 1);
  if (st.voice) say(`Prueba terminada. ${t.kind === 'km1' ? `Un kilómetro en ${Math.floor(t.timeMs / 60000)} minutos ${Math.round((t.timeMs % 60000) / 1000)} segundos` : `${t.distanceM} metros en doce minutos`}. ${vs.trim()}`);
}

export function startSession(now = Date.now()) {
  unlockAudio();
  attach();
  detector = newDetector();
  const st = settingsStore.get();
  const meta =
    st.runMode === 'intervals'
      ? { intervals: st.intervals }
      : st.runMode === 'test'
        ? { goal: TEST_GOAL[st.testKind], test: st.testKind }
        : { goal: st.goal, targetPaceS: st.targetPaceS };
  runStore.set((s) => startRun(s.status === 'finished' ? initialRun() : s, now, meta));
  armTest();
  persistActive(true);
  if (st.runMode === 'test' && st.voice) say(st.testKind === 'km1' ? 'Prueba de un kilómetro. A fondo. Corta sola al llegar.' : 'Prueba de doce minutos. A fondo hasta el final.');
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
  if (st.voice) say(lapAnnouncement(row.n, row.ms, row.paceS));
  return true;
}

export function resumeSession(now = Date.now()) {
  detector = newDetector();
  recoveredStore.set(false);
  runStore.set((s) => resumeRun(s, now));
  persistActive(true);
}

/** Finaliza y GUARDA automáticamente: nunca se pierde una carrera. */
export function finishSession(now = Date.now()) {
  runStore.set((s) => finishRun(s, now));
  detach();
  recoveredStore.set(false);
  persistActive(true);
  const s = runStore.get();
  const issues = checkRoute({ distanceM: s.distanceM, activeMs: s.activeMs, maxSpeedMs: maxSpeed(s.points), gapMs: gapMsOf(s.points), quality: gpsQuality(s), intervals: !!s.intervals });
  routeIssuesStore.set(issues);
  if (issues.some((i) => BLOCKING.includes(i))) {
    // En vehículo no se suma nada solo: inflaría kcal y récords. Se guarda sólo si lo confirmás.
    savedRunStore.set(null);
    notify({ log: true, tone: 'alert', title: 'Ruta sospechosa: no se guardó', body: 'Velocidad de vehículo. Revisala en el informe.' });
    return;
  }
  if (s.distanceM >= MIN_SAVE_M || s.activeMs >= MIN_SAVE_MS) {
    const rec = buildRecord(s, bodyKg(), uid());
    saveRun(rec);
    savedRunStore.set(rec.id);
    notify({ log: true, tone: 'ok', title: `Carrera guardada · ${(rec.distanceM / 1000).toFixed(2)} km`, body: `+${Math.round(rec.kcal)} kcal al presupuesto de hoy` });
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
  savedRunStore.set(rec.id);
  notify({ log: true, tone: 'active', title: `Guardada a mano · ${(rec.distanceM / 1000).toFixed(2)} km`, body: `+${Math.round(rec.kcal)} kcal al presupuesto de hoy` });
  return rec.id;
}

export function discardSession() {
  routeIssuesStore.set([]);
  detach();
  recoveredStore.set(false);
  savedRunStore.set(null);
  runStore.set(initialRun());
  persistActive(true);
}
