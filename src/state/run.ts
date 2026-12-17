import { beep, unlockAudio } from '@/core/audio/beep';
import { say, vibrate } from '@/core/audio/speech';
import { kmAnnouncement } from '@/core/run/announce';
import { detect, newDetector, type Detector } from '@/core/run/autopause';
import { computeSplits } from '@/core/run/splits';
import { addFix, finishRun, initialRun, pauseRun, resumeRun, startRun, type RunState } from '@/core/run/engine';
import type { GeoFix } from '@/core/gps/types';
import { createStore } from '@/core/store/store';
import { uid } from '@/core/id';
import { buildRecord } from '@/core/run/record';
import { profileStore } from './profile';
import { currentWeight } from './mission';
import { MIN_SAVE_M, MIN_SAVE_MS, saveRun } from './runs';
import { weightsStore } from './weights';
import { acquireGps, onFix } from './gps';
import { settingsStore } from './settings';

/** Carrera en curso (memoria). Vive fuera de los componentes: cambiar de pestaña no la corta. */
export const runStore = createStore<RunState>(initialRun());
/** id del registro guardado de la última carrera finalizada (null = no se guardó). */
export const savedRunStore = createStore<string | null>(null);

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
  if (Math.floor(after.distanceM / 1000) > Math.floor(before / 1000)) announceKm(after);
}

/** Aviso por km: pitido + vibración + voz (según preferencias). */
function announceKm(s: RunState) {
  const splits = computeSplits(s.points);
  const last = splits[splits.length - 1];
  if (!last) return;
  const st = settingsStore.get();
  if (st.beep) beep(1046, 110, 2);
  if (st.vibrate) vibrate([200, 100, 200]);
  // Promedio de los km anteriores (para decir si aflojaste).
  const prev = splits[splits.length - 2];
  const prevAvg = prev ? prev.atMs / 1000 / prev.km : null;
  if (st.voice) say(kmAnnouncement(last, prevAvg));
}

function attach() {
  releaseGps ??= acquireGps();
  unsubFix ??= onFix(handleFix);
}

function detach() {
  unsubFix?.();
  unsubFix = null;
  releaseGps?.();
  releaseGps = null;
}

export function startSession(now = Date.now()) {
  unlockAudio();
  attach();
  detector = newDetector();
  const st = settingsStore.get();
  runStore.set((s) => startRun(s.status === 'finished' ? initialRun() : s, now, st.runMode === 'intervals' ? { intervals: st.intervals } : { goal: st.goal, targetPaceS: st.targetPaceS }));
}

export const pauseSession = (now = Date.now()) => runStore.set((s) => pauseRun(s, now));
export function resumeSession(now = Date.now()) {
  detector = newDetector();
  runStore.set((s) => resumeRun(s, now));
}

/** Finaliza y GUARDA automáticamente: nunca se pierde una carrera. */
export function finishSession(now = Date.now()) {
  runStore.set((s) => finishRun(s, now));
  detach();
  const s = runStore.get();
  if (s.distanceM >= MIN_SAVE_M || s.activeMs >= MIN_SAVE_MS) {
    const rec = buildRecord(s, bodyKg(), uid());
    saveRun(rec);
    savedRunStore.set(rec.id);
  } else savedRunStore.set(null);
}

export function discardSession() {
  detach();
  savedRunStore.set(null);
  runStore.set(initialRun());
}
