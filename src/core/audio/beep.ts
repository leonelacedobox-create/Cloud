let ctx: AudioContext | null = null;

/** Debe llamarse en un gesto del usuario (tap) para que iOS/Android permitan audio después. */
export function unlockAudio(): void {
  try {
    const AC = window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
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

/** Pitido táctico (onda cuadrada). */
export function beep(freq = 880, ms = 120, times = 1, gap = 90, volume = 0.15): void {
  if (!ctx) return;
  const t0 = ctx.currentTime;
  for (let i = 0; i < times; i++) {
    const start = t0 + (i * (ms + gap)) / 1000;
    const osc = ctx.createOscillator();
    const g = ctx.createGain();
    osc.type = 'square';
    osc.frequency.value = freq;
    g.gain.setValueAtTime(volume, start);
    g.gain.exponentialRampToValueAtTime(0.0001, start + ms / 1000);
    osc.connect(g).connect(ctx.destination);
    osc.start(start);
    osc.stop(start + ms / 1000 + 0.02);
  }
}
