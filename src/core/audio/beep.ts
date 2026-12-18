let ctx: AudioContext | null = null;

function audioCtor(): typeof AudioContext | undefined {
  if (typeof window === 'undefined') return undefined;
  return window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
}

/** El único AudioContext de la app (null hasta el primer gesto). Lo comparten los pitidos y el ambiente de la evacuación. */
export const audioContext = (): AudioContext | null => ctx;

/** Debe llamarse en un gesto del usuario (tap) para que iOS/Android permitan audio después. */
export function unlockAudio(): void {
  try {
    const AC = audioCtor();
    if (!AC) return;
    ctx ??= new AC();
    if (ctx.state === 'suspended') void ctx.resume();
    if ('speechSynthesis' in window) {
      const u = new SpeechSynthesisUtterance('');
      u.volume = 0;
      window.speechSynthesis.speak(u);
    }
  } catch {
    /* sin audio */
  }
}


export interface Tone {
  /** frecuencia inicial (Hz) */
  f: number;
  /** frecuencia final (glissando), opcional */
  to?: number;
  /** duración (ms) */
  ms: number;
  /** retardo desde el inicio de la secuencia (ms) */
  at: number;
  wave?: OscillatorType;
  vol?: number;
}

/** Reproduce una secuencia de tonos con envolvente corta (sin clicks). */
export function playTones(tones: readonly Tone[]): void {
  if (!ctx || ctx.state !== 'running') return;
  const t0 = ctx.currentTime + 0.005;
  for (const t of tones) {
    const start = t0 + t.at / 1000;
    const end = start + t.ms / 1000;
    const osc = ctx.createOscillator();
    const g = ctx.createGain();
    osc.type = t.wave ?? 'square';
    osc.frequency.setValueAtTime(t.f, start);
    if (t.to) osc.frequency.exponentialRampToValueAtTime(t.to, end);
    g.gain.setValueAtTime(0.0001, start);
    g.gain.exponentialRampToValueAtTime(t.vol ?? 0.12, start + 0.004);
    g.gain.exponentialRampToValueAtTime(0.0001, end);
    osc.connect(g).connect(ctx.destination);
    osc.start(start);
    osc.stop(end + 0.02);
  }
}

/** Pitido táctico (onda cuadrada). */
export function beep(freq = 880, ms = 120, times = 1, gap = 90, volume = 0.15): void {
  playTones(Array.from({ length: times }, (_, i) => ({ f: freq, ms, at: i * (ms + gap), vol: volume })));
}
