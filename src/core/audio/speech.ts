let voice: SpeechSynthesisVoice | null | undefined;

function pickVoice(): SpeechSynthesisVoice | null {
  const vs = window.speechSynthesis.getVoices();
  return vs.find((v) => v.lang === 'es-AR') ?? vs.find((v) => v.lang.startsWith('es-')) ?? vs.find((v) => v.lang.startsWith('es')) ?? null;
}

/** Voz sintética en español. Silencioso si el navegador no la soporta. */
export function say(text: string): void {
  if (typeof window === 'undefined' || !('speechSynthesis' in window)) return;
  if (voice === undefined || voice === null) voice = pickVoice();
  const u = new SpeechSynthesisUtterance(text);
  u.lang = voice?.lang ?? 'es-ES';
  if (voice) u.voice = voice;
  u.rate = 1.05;
  window.speechSynthesis.cancel();
  window.speechSynthesis.speak(u);
}

export const vibrate = (pattern: number | number[]) => {
  try {
    navigator.vibrate?.(pattern);
  } catch {
    /* no soportado */
  }
};
