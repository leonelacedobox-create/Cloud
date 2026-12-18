import { audioContext, beep, playTones, unlockAudio } from '@/core/audio/beep';
import { say } from '@/core/audio/speech';
import { SFX } from '@/core/audio/sfx';
import { buzz } from '@/state/feedback';
import { notify } from '@/state/notify';
import { settingsStore } from '@/state/settings';
import {
  briefingLine,
  checkpointLine,
  createVoiceQueue,
  crossMark,
  finalLine,
  FRENZY_END_LINE,
  FRENZY_LINE,
  GO_LINE,
  hotLine,
  markLine,
  mixFor,
  PAUSE_LINE,
  speechMs,
  STALL_LINE,
  TEST_LINE,
  type Mix,
} from './callouts';
import { CHECKPOINTS, hotZoneM } from './config';
import { inFrenzy, inHotZone, isLive, stalled, type EvacLive } from './engine';

/**
 * Audio de la evacuación (C2 0.0.103). Una sola voz, un solo AudioContext y la misma vibración de la app:
 * - Voz: `say()` (en el APK, el TextToSpeech de Android) detrás de una cola con 12 s de pausa mínima. Los km, las
 *   vueltas y la señal de la carrera pasan por la misma cola.
 * - Ambiente, en el AudioContext de los pitidos: la horda (ruido grave + gruñido, o la pista local si existe) con un
 *   pasa-bajos que se abre a medida que se acerca, y un latido que se acelera bajo 120 m.
 * - Vibración con los patrones de Ajustes (`buzz`, que ya va en try/catch): largada, cercanía, crítico, atrapado y
 *   extracción. Si el sistema corta el audio, en crítico la vibración se repite cada 8 s.
 * - Extras (C2 0.0.105): frenesí y extracción caliente (frase, vibración «la horda acelera» y la horda más fuerte),
 *   punto de control (frase con las kcal reales y vibración propia). Sin señal de GPS no se dice «Frenaste».
 * Se desbloquea en el toque de «Iniciar» (gesto del usuario), que además lanza el briefing.
 */

// ── Pista local opcional: `sounds/horda.ogg` o `sounds/horda.mp3` (vacío de fábrica: suena la horda sintetizada) ──
const SLOT = import.meta.glob<string>('./sounds/horda.{ogg,mp3}', { eager: true, query: '?url', import: 'default' });
const SLOT_URL = SLOT['./sounds/horda.ogg'] ?? SLOT['./sounds/horda.mp3'] ?? null;
/** undefined: sin cargar todavía; null: no hay o no se pudo leer. */
let slotBuf: AudioBuffer | null | undefined;

interface Ambience {
  ctx: AudioContext;
  master: GainNode;
  horde: GainNode;
  filter: BiquadFilterNode;
  /** fuentes fijas (trémolo) */
  fixed: AudioScheduledSourceNode[];
  /** fuentes de la horda (sintetizada o pista) */
  voice: AudioScheduledSourceNode[];
  nextBeat: number;
  mix: Mix;
  ending: boolean;
}
let amb: Ambience | null = null;

const queue = createVoiceQueue(speakNow);
/** Ajustes de la evacuación en curso. */
let wantAmbience = false;
let active = false;
let said: number[] = [];
let lastSecs = -1;
let wasPaused = false;
let stallSince: number | null = null;
let stallSaid = false;
let lastCritBuzz = 0;
/** el sistema cortó el audio con la app oculta (pantalla apagada) */
let cut = false;
let cutNoticed = false;
/** La evacuación que suena ahora (para el gesto que destraba el audio tras recuperar la app). */
let current: EvacLive | null = null;
let listening = false;
let watchedCtx: AudioContext | null = null;

function speakNow(text: string) {
  if (!settingsStore.get().voice) return;
  duck(speechMs(text));
  say(text);
}

/** La voz tapa al ambiente mientras habla. */
function duck(ms: number) {
  if (!amb || amb.ending) return;
  const g = amb.master.gain;
  const t = amb.ctx.currentTime;
  g.cancelScheduledValues(t);
  g.setTargetAtTime(0.35, t, 0.05);
  g.setTargetAtTime(1, t + ms / 1000, 0.4);
}

/** Ruido marrón (grave, como un arrastre), sin salto en la unión del bucle. */
function brownNoise(ctx: AudioContext, s: number): AudioBuffer {
  const n = Math.floor(ctx.sampleRate * s);
  const b = ctx.createBuffer(1, n, ctx.sampleRate);
  const d = b.getChannelData(0);
  let last = 0;
  for (let i = 0; i < n; i++) {
    last = (last + 0.02 * (Math.random() * 2 - 1)) / 1.02;
    d[i] = last * 3.5;
  }
  const drift = (d[n - 1] ?? 0) - (d[0] ?? 0);
  for (let i = 0; i < n; i++) d[i] = (d[i] ?? 0) - (drift * i) / (n - 1);
  return b;
}

function hordeSources(ctx: AudioContext, into: AudioNode): AudioScheduledSourceNode[] {
  if (slotBuf) {
    const s = ctx.createBufferSource();
    s.buffer = slotBuf;
    s.loop = true;
    s.connect(into);
    s.start();
    return [s];
  }
  const noise = ctx.createBufferSource();
  noise.buffer = brownNoise(ctx, 3);
  noise.loop = true;
  noise.connect(into);
  noise.start();
  const out: AudioScheduledSourceNode[] = [noise];
  // gruñido: dos sierras graves desafinadas, cada una con un vibrato lento distinto
  for (const [f, rate] of [
    [55, 0.6],
    [82, 0.45],
  ] as const) {
    const o = ctx.createOscillator();
    o.type = 'sawtooth';
    o.frequency.value = f;
    const lfo = ctx.createOscillator();
    lfo.frequency.value = rate;
    const depth = ctx.createGain();
    depth.gain.value = f * 0.08;
    lfo.connect(depth).connect(o.frequency);
    const g = ctx.createGain();
    g.gain.value = 0.25;
    o.connect(g).connect(into);
    o.start();
    lfo.start();
    out.push(o, lfo);
  }
  return out;
}

function build(ctx: AudioContext): Ambience {
  const master = ctx.createGain();
  master.gain.value = 0.0001;
  master.connect(ctx.destination);
  const horde = ctx.createGain();
  horde.gain.value = 0.0001;
  // la horda respira: trémolo lento entre 50 y 100 %
  const trem = ctx.createGain();
  trem.gain.value = 0.75;
  const lfo = ctx.createOscillator();
  lfo.frequency.value = 0.35;
  const depth = ctx.createGain();
  depth.gain.value = 0.25;
  lfo.connect(depth).connect(trem.gain);
  lfo.start();
  const filter = ctx.createBiquadFilter();
  filter.type = 'lowpass';
  filter.frequency.value = 160;
  filter.Q.value = 1.5;
  filter.connect(trem).connect(horde).connect(master);
  master.gain.setTargetAtTime(1, ctx.currentTime, 0.6);
  return { ctx, master, horde, filter, fixed: [lfo], voice: hordeSources(ctx, filter), nextBeat: 0, mix: mixFor(Infinity, 'IDLE'), ending: false };
}

/** Lee la pista local una vez; si llega con la horda sonando, la reemplaza. */
async function loadSlot(ctx: AudioContext) {
  if (!SLOT_URL || slotBuf !== undefined) return;
  slotBuf = null;
  try {
    const r = await fetch(SLOT_URL);
    if (!r.ok) return;
    slotBuf = await ctx.decodeAudioData(await r.arrayBuffer());
  } catch {
    slotBuf = null;
    return;
  }
  if (amb && !amb.ending && amb.ctx === ctx) {
    const t = ctx.currentTime;
    for (const s of amb.voice) s.stop(t + 0.05);
    amb.voice = hordeSources(ctx, amb.filter);
  }
}

/** Golpe del latido: triángulo grave que cae (se oye también en el parlante del teléfono). */
function thump(a: Ambience, at: number, vol: number) {
  const o = a.ctx.createOscillator();
  const g = a.ctx.createGain();
  o.type = 'triangle';
  o.frequency.setValueAtTime(95, at);
  o.frequency.exponentialRampToValueAtTime(48, at + 0.14);
  g.gain.setValueAtTime(0.0001, at);
  g.gain.exponentialRampToValueAtTime(Math.max(0.001, vol), at + 0.012);
  g.gain.exponentialRampToValueAtTime(0.0001, at + 0.16);
  o.connect(g).connect(a.master);
  o.start(at);
  o.stop(at + 0.2);
}

/** Agenda los latidos de los próximos `aheadS` segundos (el reloj de 1 s los va renovando). */
function scheduleBeats(a: Ambience, aheadS = 1.6) {
  const now = a.ctx.currentTime;
  if (!a.mix.bpm) {
    a.nextBeat = 0;
    return;
  }
  if (a.nextBeat < now) a.nextBeat = now + 0.05;
  while (a.nextBeat < now + aheadS) {
    thump(a, a.nextBeat, a.mix.heart);
    thump(a, a.nextBeat + 0.17, a.mix.heart * 0.65);
    a.nextBeat += 60 / a.mix.bpm;
  }
}

function applyMix(a: Ambience, mix: Mix, aheadS?: number) {
  if (a.ending) return;
  const t = a.ctx.currentTime;
  a.horde.gain.setTargetAtTime(Math.max(0.0001, mix.horde), t, 0.8);
  a.filter.frequency.setTargetAtTime(mix.cutoff, t, 0.8);
  a.mix = mix;
  scheduleBeats(a, aheadS);
}

function startAmbience(l: EvacLive) {
  const ctx = audioContext();
  if (!ctx || amb) return;
  amb = build(ctx);
  void loadSlot(ctx);
  applyMix(amb, mixFor(l.gapM, l.phase));
}

/** Apaga el ambiente en `fadeS` segundos (`fromS`: cuándo empieza a bajar). */
function stopAmbience(fadeS: number, fromS = 0) {
  const a = amb;
  if (!a) return;
  amb = null;
  a.ending = true;
  const t = a.ctx.currentTime;
  const g = a.master.gain;
  g.cancelScheduledValues(t);
  g.setTargetAtTime(0.0001, t + fromS, fadeS / 4);
  const end = t + fromS + fadeS + 0.1;
  for (const s of [...a.fixed, ...a.voice]) {
    try {
      s.stop(end);
    } catch {
      /* ya parada */
    }
  }
  const first = a.fixed[0];
  if (first) first.onended = () => a.master.disconnect();
}

/** Remate sonoro del final: la horda se abalanza (atrapado) o se aleja con el arpegio de logro (extracción). */
function sting(l: EvacLive) {
  const a = amb;
  if (l.phase === 'CAUGHT') {
    if (a) {
      const t = a.ctx.currentTime;
      a.horde.gain.setTargetAtTime(0.5, t, 0.1);
      a.filter.frequency.setTargetAtTime(2600, t, 0.15);
    }
    stopAmbience(3, 1.2);
    playTones([{ f: 220, to: 55, ms: 1200, at: 0, wave: 'sawtooth', vol: 0.1 }]);
  } else if (l.phase === 'EXTRACTED') {
    stopAmbience(1.5);
    playTones(SFX.success);
  } else stopAmbience(0.6);
}

const audible = () => !!amb && amb.ctx.state === 'running';

function onGesture() {
  if (!active) return;
  const ctx = audioContext();
  if (!ctx || ctx.state !== 'running') unlockAudio();
  if (wantAmbience && !amb && current) startAmbience(current);
}

function onStateChange() {
  const ctx = audioContext();
  if (active && ctx && ctx.state !== 'running' && typeof document !== 'undefined' && document.visibilityState === 'hidden') cut = true;
}

function onVisible() {
  if (!active || document.visibilityState !== 'visible') return;
  const ctx = audioContext();
  if (ctx && ctx.state !== 'running') void ctx.resume().catch(() => undefined);
  if (cut && !cutNoticed) {
    cutNoticed = true;
    notify({
      key: 'evac-audio',
      log: true,
      tone: 'alert',
      title: 'El sistema cortó el sonido',
      body: 'Con la pantalla apagada se pausó el audio de la horda; la vibración siguió avisando. En Android: Ajustes → Apps → DEFICIT//OS → Batería → Sin restricciones.',
    });
  }
}

function listen() {
  if (typeof document === 'undefined') return;
  if (!listening) {
    listening = true;
    document.addEventListener('pointerdown', onGesture, true);
    document.addEventListener('visibilitychange', onVisible);
  }
  const ctx = audioContext();
  if (ctx && ctx !== watchedCtx) {
    watchedCtx = ctx;
    ctx.addEventListener('statechange', onStateChange);
  }
}

function unlisten() {
  if (!listening || typeof document === 'undefined') return;
  listening = false;
  document.removeEventListener('pointerdown', onGesture, true);
  document.removeEventListener('visibilitychange', onVisible);
}

function resetState(l: EvacLive) {
  queue.reset();
  active = true;
  current = l;
  wantAmbience = l.cfg.ambience;
  said = [];
  lastSecs = -1;
  wasPaused = false;
  stallSince = null;
  stallSaid = false;
  lastCritBuzz = 0;
  cut = false;
  cutNoticed = false;
}

/** En el toque de «Iniciar» (o del simulacro): destraba el audio, arranca el ambiente y dice el briefing. */
export function beginEvacSound(l: EvacLive, now = Date.now()) {
  stopAmbience(0.2);
  resetState(l);
  unlockAudio();
  listen();
  if (wantAmbience) startAmbience(l);
  queue.push({ key: 'brief', text: briefingLine(l.cfg, l.sim), prio: 3, at: now, ttl: 0, urgent: true });
}

/** Tras recuperar la app: sin briefing; el ambiente vuelve con el primer toque (el navegador lo exige). */
export function resumeEvacSound(l: EvacLive) {
  stopAmbience(0.2);
  resetState(l);
  said = crossMark([], l.gapM).said;
  wasPaused = true;
  listen();
  if (wantAmbience && audioContext()?.state === 'running') startAmbience(l);
}

/** Frases de la carrera (km, vuelta, señal): esperan su turno en la cola, detrás de los avisos de la horda. */
export function queueRunLine(text: string, now = Date.now()) {
  queue.push({ key: 'run', text, prio: 0, at: now, ttl: 25_000 });
}

export interface SoundCtx {
  /** pausa táctica de la carrera */
  paused: boolean;
  /** sin lecturas del GPS (o el corte del panel de prueba): quieto no es frenado */
  noSignal: boolean;
  /** kcal reales hasta ahora (null: simulacro); se pide solo al llegar a un punto de control */
  kcal: () => number | null;
}
const QUIET: SoundCtx = { paused: false, noSignal: false, kcal: () => null };

/** Cada paso del motor (reloj de 1 s y cada lectura). */
export function updateEvacSound(prev: EvacLive | null, next: EvacLive | null, o: SoundCtx = QUIET, now = Date.now()) {
  const paused = o.paused;
  if (!next) {
    if (active) {
      active = false;
      current = null;
      queue.reset();
      stopAmbience(0.4);
      unlisten();
    }
    return;
  }
  if (!active) return;
  current = next;
  const st = settingsStore.get();
  const changed = prev?.phase !== next.phase;
  // (sin el guardián de tipo de isOver: `next` sigue siendo una evacuación en la otra rama)
  if (next.phase === 'EXTRACTED' || next.phase === 'CAUGHT' || next.phase === 'ABORTED') {
    if (!changed) return;
    active = false;
    unlisten();
    sting(next);
    if (next.phase === 'EXTRACTED') buzz('evacExtract');
    else if (next.phase === 'CAUGHT') buzz('evacCaught');
    queue.push({ key: 'end', text: finalLine(next), prio: 3, at: now, ttl: 0, urgent: true });
    return;
  }
  if (next.phase === 'COUNTDOWN') {
    const secs = Math.ceil((next.goAt - next.lastT) / 1000);
    if (secs !== lastSecs && secs >= 1 && secs <= 3 && st.beep) beep(880, 90);
    lastSecs = secs;
  } else {
    if (prev?.phase === 'COUNTDOWN') {
      queue.push({ key: 'go', text: GO_LINE, prio: 3, at: now, ttl: 0, urgent: true });
      if (st.beep) beep(1320, 260);
      buzz('evacGo');
    }
    const critNow = next.phase === 'CRITICAL' && prev?.phase !== 'CRITICAL';
    if (critNow) {
      buzz('evacCritical');
      lastCritBuzz = now;
    }
    const m = crossMark(said, next.gapM);
    said = m.said;
    if (m.mark !== null) {
      queue.push({ key: 'gap', text: markLine(m.mark), prio: 2, at: now, ttl: 10_000 });
      if (!critNow) buzz('evacNear');
    }
    if (paused) {
      if (!wasPaused) queue.push({ key: 'pause', text: PAUSE_LINE, prio: 1, at: now, ttl: 8000 });
      stallSince = null;
      stallSaid = false;
    } else if (!o.noSignal && stalled(next) && now - next.goAt >= 8000) {
      stallSince ??= now;
      if (!stallSaid && now - stallSince >= 4000) {
        queue.push({ key: 'stall', text: STALL_LINE, prio: 1, at: now, ttl: 8000 });
        stallSaid = true;
      }
    } else {
      stallSince = null;
      stallSaid = false;
    }
    if (prev && prev.phase !== 'COUNTDOWN') extras(prev, next, o, now);
    // sin sonido (apagado o cortado por el sistema), en crítico la vibración insiste
    if (next.phase === 'CRITICAL' && !audible() && now - lastCritBuzz >= 8000) {
      buzz('evacCritical');
      lastCritBuzz = now;
    }
  }
  wasPaused = paused;
  if (amb && isLive(next)) applyMix(amb, mixFor(next.gapM, next.phase, next.surge > 1));
  queue.pump(now);
}

/** Frenesí, extracción caliente y puntos de control: lo que cambió entre dos pasos. */
function extras(prev: EvacLive, next: EvacLive, o: SoundCtx, now: number) {
  if (inFrenzy(next) && !inFrenzy(prev)) {
    queue.push({ key: 'surge', text: FRENZY_LINE, prio: 3, at: now, ttl: 12_000 });
    buzz('evacSurge');
  } else if (!inFrenzy(next) && inFrenzy(prev)) queue.push({ key: 'surge', text: FRENZY_END_LINE, prio: 1, at: now, ttl: 10_000 });
  if (inHotZone(next) && !inHotZone(prev)) {
    queue.push({ key: 'hot', text: hotLine(hotZoneM(next.cfg)), prio: 3, at: now, ttl: 15_000 });
    buzz('evacSurge');
  }
  if (next.cps > prev.cps) {
    queue.push({ key: 'cp', text: checkpointLine(next.cps, CHECKPOINTS.length, o.kcal()), prio: 2, at: now, ttl: 15_000 });
    buzz('evacCheckpoint');
  }
}

/** «Probar voz» del panel de prueba: sale ya, por la misma voz (con «Voz» apagada en Correr, no suena). */
export function testEvacVoice(now = Date.now()) {
  unlockAudio();
  if (active) queue.push({ key: 'test', text: TEST_LINE, prio: 3, at: now, ttl: 0, urgent: true });
  else speakNow(TEST_LINE);
}

/** «Probar sonido» de la hoja: 4 s de horda a 30 m con latido, una frase y la vibración de crítico. */
export function previewEvacSound() {
  unlockAudio();
  if (active) return;
  const line = markLine(25);
  buzz('evacCritical', { force: true });
  const ctx = audioContext();
  if (ctx && !amb) {
    amb = build(ctx);
    void loadSlot(ctx);
    applyMix(amb, mixFor(30, 'CRITICAL'), 4);
    duck(speechMs(line));
    setTimeout(() => !active && stopAmbience(1), 4000);
  }
  say(line);
}
