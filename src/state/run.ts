import { detect, newDetector, type Detector } from '@/core/run/autopause';
import { addFix, finishRun, initialRun, pauseRun, resumeRun, startRun, type RunState } from '@/core/run/engine';
import type { GeoFix } from '@/core/gps/types';
import { createStore } from '@/core/store/store';
import { acquireGps, onFix } from './gps';
import { settingsStore } from './settings';

/** Carrera en curso (memoria). Vive fuera de los componentes: cambiar de pestaña no la corta. */
export const runStore = createStore<RunState>(initialRun());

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
  runStore.set((x) => addFix(x, f));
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
  attach();
  detector = newDetector();
  runStore.set((s) => startRun(s.status === 'finished' ? initialRun() : s, now));
}

export const pauseSession = (now = Date.now()) => runStore.set((s) => pauseRun(s, now));
export function resumeSession(now = Date.now()) {
  detector = newDetector();
  runStore.set((s) => resumeRun(s, now));
}

export function finishSession(now = Date.now()) {
  runStore.set((s) => finishRun(s, now));
  detach();
}

export function discardSession() {
  detach();
  runStore.set(initialRun());
}
