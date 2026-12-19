import { createStore, useReadable } from '@/core/store/store';
import { dec, int } from '@/core/format/number';
import { notify } from '@/state/notify';
import { finishRoutine, routineStore } from '@/state/routine';
import { bodyKg, finishSession, routeIssuesStore, runStore, savedRunStore, setRunAddon, startSession, type RunAddon } from '@/state/run';
import { gpsStore } from '@/state/gps';
import { LOST_S } from '@/core/gps/issue';
import { kcalFromTrack } from '@/core/run/calories';
import { setExtraDebt } from '@/state/debt';
import { BLOCKING } from '@/core/run/routeCheck';
import { dayKey } from '@/core/time/dates';
import { hideRoutine } from '@/state/sheets';
import { lockRun } from '@/state/runLock';
import { abortEvac, evacFilter, forceFrenzy, isLive, isOver, leftM, progressM, startEvac, stepEvac, type EvacLive } from './engine';
import { dropEvacResult, evacStore, patchEvacResult, putEvacResult, saveEvacLive } from './storageAdapter';
import { debtByDay, resultOf, visibleResults, type EvacResult } from './results';
import { beginEvacSound, queueRunLine, resumeEvacSound, updateEvacSound, type SoundCtx } from './audioEngine';
import { resolveStory } from './story';

/**
 * Sesión del Protocolo de Evacuación (C2 0.0.101). Con GPS va enganchada a la carrera normal: mismo GPS, misma
 * distancia real, mismo guardado en el historial. El motor avanza con un reloj de 1 s (la horda no espera lecturas)
 * y además después de cada lectura. Al extraer o caer, la carrera se finaliza y se guarda sola.
 * Simulacro: sin GPS ni carrera; la velocidad sale de un deslizador y nada va al historial.
 */

/** Evacuación en curso o recién resuelta (memoria). Al disco va cada 5 s, en cada cambio de estado y al ocultar la app. */
const liveStore = createStore<EvacLive | null>(null);
/** Velocidad del simulacro (km/h). */
const drillKmhStore = createStore<number>(0);
/** Sin lecturas del GPS (o el corte simulado del panel de prueba): el HUD no dice «frenado» (C2 0.0.105). */
const noSignalStore = createStore<boolean>(false);
/** Hasta cuándo dura el corte de GPS simulado (ms; 0: ninguno). */
const drillLostStore = createStore<number>(0);

export const useEvacLive = () => useReadable(liveStore);
export const useDrillKmh = () => useReadable(drillKmhStore);
export const useEvacNoSignal = () => useReadable(noSignalStore);
export const useDrillLostUntil = () => useReadable(drillLostStore);
export const setDrillKmh = (kmh: number) => drillKmhStore.set(Math.min(18, Math.max(0, kmh)));

const TICK_MS = 1000;
const SAVE_EVERY_MS = 5000;
let timer: ReturnType<typeof setInterval> | null = null;
let lastSave = 0;
/** Distancia del simulacro: la recorrida y la que ve el motor (en un corte de GPS simulado se congela). */
let drillM = 0;
let drillSeenM = 0;

const ADDON: RunAddon = {
  filter: (f, s) => evacFilter(s.anchor?.t ?? s.resumedAt ?? f.t, f.t),
  noAutoPause: true,
  afterFix: () => tick(),
  // km, vueltas y señal de la carrera: por la cola de voz de la evacuación (no pisan los avisos de la horda)
  say: (text) => queueRunLine(text),
};

function arm() {
  timer ??= setInterval(() => tick(), TICK_MS);
}
function disarm() {
  if (timer) clearInterval(timer);
  timer = null;
}

/** Sin lecturas hace más de 15 s (lo mismo que el aviso de la carrera) o el GPS bloqueado. */
function gpsLost(now: number): boolean {
  const g = gpsStore.get();
  return g.status === 'denied' || g.status === 'unavailable' || !g.last || now - g.last.t > LOST_S * 1000;
}

function soundCtx(l: EvacLive | null, now: number): SoundCtx {
  if (!l || l.sim) return { paused: false, noSignal: !!l && now < drillLostStore.get(), kcal: () => null };
  return { paused: runStore.get().status === 'paused', noSignal: gpsLost(now), kcal: () => kcalFromTrack(runStore.get().points, bodyKg()) };
}

function commit(next: EvacLive | null, force = false) {
  const prev = liveStore.get();
  if (next === prev) return;
  liveStore.set(next);
  const now = Date.now();
  const changed = prev?.phase !== next?.phase;
  const ctx = soundCtx(next, now);
  noSignalStore.set(isLive(next) && next.phase !== 'COUNTDOWN' && ctx.noSignal);
  updateEvacSound(prev, next, ctx, now);
  if (force || changed || now - lastSave >= SAVE_EVERY_MS) {
    saveEvacLive(next);
    lastSave = now;
  }
  // el «ya»: bloqueo anti-toque (el teléfono va al bolsillo); se libera manteniendo apretado, como siempre
  if (next && !next.sim && prev?.phase === 'COUNTDOWN' && next.phase === 'ACTIVE') lockRun();
  if (next && isOver(next) && changed) settle(next);
}

/**
 * Resuelta: se apaga el reloj; con GPS se anota el resultado (y la deuda, si corresponde) y la carrera se cierra y se
 * guarda (los km reales van al historial siempre). Abortada: se anota solo si la carrera se finalizó (descartada, no).
 */
function settle(l: EvacLive) {
  disarm();
  if (l.sim) return;
  const end = l.endedAt ?? Date.now();
  if (l.phase === 'ABORTED') {
    if (runStore.get().status === 'finished') putEvacResult(resultOf(l, dayKey(new Date(end)), savedRunStore.get()));
    return;
  }
  // antes de cerrar la carrera: la deuda ya está cuando el HUD se redibuja con la carrera nueva
  const res = resultOf(l, dayKey(new Date(end)));
  putEvacResult(res);
  const km = dec(progressM(l) / 1000, 2);
  const debt = res.debtKm > 0 ? ` +${dec(res.debtKm)} km de deuda.` : '';
  if (l.phase === 'EXTRACTED') notify({ log: true, tone: 'ok', title: 'Extracción completada', body: `${km} km reales. La horda quedó a ${int(l.gapM)} m.` });
  else notify({ log: true, tone: 'alert', title: 'Baja en combate', body: `La horda te alcanzó a ${dec(leftM(l) / 1000, 2)} km del helicóptero. Los km reales quedan en el historial.${debt}` });
  const r = runStore.get();
  if (r.status === 'running' || r.status === 'paused') finishSession(end);
}

/** Resultado cuya carrera frenó el filtro (vehículo) y espera «Guardar igual» o descartar. */
let pendingAt: number | null = null;
const overReal = () => {
  const l = liveStore.get();
  return l && !l.sim && isOver(l) && l.endedAt !== null ? l.endedAt : null;
};

/** La carrera recién guardada (sola, o con «Guardar igual») le pone su id al resultado. */
savedRunStore.subscribe(() => {
  const id = savedRunStore.get();
  const at = overReal();
  if (id && at !== null) {
    patchEvacResult(at, { runId: id });
    pendingAt = null;
  }
});
routeIssuesStore.subscribe(() => {
  const at = overReal();
  if (at !== null && !savedRunStore.get() && routeIssuesStore.get().some((i) => BLOCKING.includes(i))) pendingAt = at;
});

// Deuda de las bajas en combate, para el libro de deuda de la app: solo de carreras que siguen en el historial (o que
// no llegaron a guardarse por cortas). Mismo objeto mientras no cambie nada (es la llave del memo de la deuda).
let debtMemo: { log: readonly EvacResult[]; runs: readonly { id: string }[]; v: Record<string, number> } | null = null;
setExtraDebt((runs) => {
  const log = evacStore.get().log;
  if (debtMemo && debtMemo.log === log && debtMemo.runs === runs) return debtMemo.v;
  debtMemo = { log, runs, v: debtByDay(visibleResults(log, new Set(runs.map((r) => r.id)))) };
  return debtMemo.v;
});

function tick(now = Date.now()) {
  const l = liveStore.get();
  if (!isLive(l)) return disarm();
  if (l.sim) {
    drillM += (drillKmhStore.get() / 3.6) * Math.max(0, (now - l.lastT) / 1000);
    // corte simulado: el motor no ve avance; al volver la señal llegan todos los metros juntos (como con el GPS real)
    if (now >= drillLostStore.get()) drillSeenM = drillM;
    return commit(stepEvac(l, now, drillSeenM));
  }
  const r = runStore.get();
  // la carrera se cortó por fuera (Finalizar, descartar): evacuación abortada
  if (r.status !== 'running' && r.status !== 'paused') return commit(abortEvac(l, now));
  commit(stepEvac(l, now, r.distanceM));
}

/** Larga la evacuación con GPS: carrera libre con el add-on enganchado y 10 s de cuenta regresiva. */
export function startEvacuation(now = Date.now()): boolean {
  const r = runStore.get();
  if (r.status === 'running' || r.status === 'paused' || isLive(liveStore.get())) return false;
  // calentamiento a medias: se guarda lo hecho y se larga (igual que la carrera normal)
  if (routineStore.get()?.kind === 'warmup') {
    finishRoutine();
    hideRoutine();
  }
  startSession(now, ADDON);
  // la historia: «Rotan» pasa a la que sigue (una por evacuación anotada) y queda fija en esta evacuación
  const live = startEvac(resolveStory(evacStore.get().config, evacStore.get().log.length), now, { sim: false, distanceM: 0 });
  beginEvacSound(live, now); // en el mismo toque: el navegador deja sonar el audio y la voz
  commit(live, true);
  arm();
  return true;
}

/** Simulacro: misma física, sin GPS ni historial. Arranca a la velocidad de la horda (la brecha quieta). */
export function startDrill(now = Date.now()): boolean {
  const r = runStore.get();
  if (r.status === 'running' || r.status === 'paused' || isLive(liveStore.get())) return false;
  const cfg = resolveStory(evacStore.get().config, Math.floor(now / 1000));
  drillM = 0;
  drillSeenM = 0;
  drillLostStore.set(0);
  drillKmhStore.set(cfg.hordeSpeedKmh);
  const live = startEvac(cfg, now, { sim: true, distanceM: 0 });
  beginEvacSound(live, now);
  commit(live, true);
  arm();
  return true;
}

export function endDrill(now = Date.now()) {
  const l = liveStore.get();
  drillLostStore.set(0);
  if (l?.sim && isLive(l)) commit(abortEvac(l, now));
}

// ── Panel de prueba del simulacro (C2 0.0.105): solo con «Panel de prueba» prendido, nunca en una evacuación real ──

/** Desata un frenesí ya (40 s a +35 %), con o sin «Oleadas». */
export function drillFrenzy() {
  const l = liveStore.get();
  if (l?.sim && isLive(l)) commit(forceFrenzy(l));
}

/** Corta el GPS simulado `secs` segundos: la horda sigue y tu avance llega todo junto al volver. */
export function drillGpsLoss(secs = 15, now = Date.now()) {
  const l = liveStore.get();
  if (!l?.sim || !isLive(l) || l.phase === 'COUNTDOWN') return;
  drillLostStore.set(now + secs * 1000);
  noSignalStore.set(true);
}

/** Cierra el resultado (simulacro) o lo olvida al cerrar el informe de la carrera. */
export function closeEvac() {
  const l = liveStore.get();
  if (isLive(l) && !l.sim) return;
  disarm();
  commit(null, true);
}

// La carrera se cortó o se cerró el informe: la evacuación acompaña.
runStore.subscribe(() => {
  const l = liveStore.get();
  if (!l || l.sim) return;
  const s = runStore.get().status;
  if (isLive(l) && s !== 'running' && s !== 'paused') {
    commit(abortEvac(l, Date.now()));
    // descartada (no finalizada): no hay informe que la muestre ni resultado que anotar; no queda nada en disco
    if (s === 'idle') commit(null, true);
  } else if (isOver(l) && s === 'idle') {
    // ruta frenada por el filtro (vehículo) que no se guardó: sin carrera, tampoco cuenta el resultado ni su deuda
    if (pendingAt !== null) dropEvacResult(pendingAt);
    pendingAt = null;
    commit(null, true);
  }
});

if (typeof document !== 'undefined') {
  const flush = () => {
    const l = liveStore.get();
    if (isLive(l)) saveEvacLive(l);
  };
  document.addEventListener('visibilitychange', () => document.visibilityState === 'hidden' && flush());
  window.addEventListener('pagehide', flush);
}

/**
 * Al abrir la app, después de recuperar la carrera: si había una evacuación viva y la carrera volvió, sigue (desde
 * donde quedó: lo recorrido no se pierde y la horda no avanza por el tiempo que la app estuvo cerrada). Lo demás se
 * descarta: un simulacro no sobrevive a un cierre y un resultado viejo ya no tiene informe.
 */
export function recoverEvac(now = Date.now()) {
  const l = evacStore.get().live;
  if (!l) return;
  const r = runStore.get();
  if (!isLive(l) || l.sim || (r.status !== 'running' && r.status !== 'paused')) {
    saveEvacLive(null);
    return;
  }
  const done = progressM(l);
  const back = { ...l, lastT: now, moveT: now, lastM: r.distanceM, baseM: l.phase === 'COUNTDOWN' ? r.distanceM : r.distanceM - done };
  liveStore.set(back);
  resumeEvacSound(back);
  setRunAddon(ADDON);
  disarm();
  arm();
}
