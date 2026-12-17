import { addFix, finishRun, initialRun, pauseRun, resumeRun, startRun, type RunState } from '@/core/run/engine';
import { createStore } from '@/core/store/store';
import { acquireGps, onFix } from './gps';

/** Carrera en curso (memoria). Vive fuera de los componentes: cambiar de pestaña no la corta. */
export const runStore = createStore<RunState>(initialRun());

let releaseGps: (() => void) | null = null;
let unsubFix: (() => void) | null = null;

function attach() {
  releaseGps ??= acquireGps();
  unsubFix ??= onFix((f) => runStore.set((s) => addFix(s, f)));
}

function detach() {
  unsubFix?.();
  unsubFix = null;
  releaseGps?.();
  releaseGps = null;
}

export function startSession(now = Date.now()) {
  attach();
  runStore.set((s) => startRun(s.status === 'finished' ? initialRun() : s, now));
}

export const pauseSession = (now = Date.now()) => runStore.set((s) => pauseRun(s, now));
export const resumeSession = (now = Date.now()) => runStore.set((s) => resumeRun(s, now));

export function finishSession(now = Date.now()) {
  runStore.set((s) => finishRun(s, now));
  detach();
}

export function discardSession() {
  detach();
  runStore.set(initialRun());
}
