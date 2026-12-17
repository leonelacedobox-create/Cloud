import { DEFAULT_VOICE, pickVoice, requestLang, type VoiceCfg } from './voice';

let cfg: VoiceCfg = DEFAULT_VOICE;
let voice: SpeechSynthesisVoice | null | undefined;
const listeners = new Set<() => void>();

const synth = (): SpeechSynthesis | null => (typeof window !== 'undefined' && 'speechSynthesis' in window ? window.speechSynthesis : null);

/** Voces que ofrece el sistema (las de Chrome llegan tarde: avisan con voiceschanged). */
export function listVoices(): SpeechSynthesisVoice[] {
  try {
    return synth()?.getVoices() ?? [];
  } catch {
    return [];
  }
}

let watching = false;
/** Avisa cuando cambia la lista de voces. Devuelve la baja. */
export function onVoicesChanged(fn: () => void): () => void {
  listeners.add(fn);
  const s = synth();
  if (s && !watching) {
    watching = true;
    try {
      s.addEventListener('voiceschanged', () => {
        voice = undefined;
        for (const l of listeners) l();
      });
    } catch {
      /* sin eventos (puente de Android): la lista no cambia */
    }
  }
  return () => listeners.delete(fn);
}

/** Fija acento, voz, velocidad, tono y volumen para lo que se diga desde ahora. */
export function setVoiceConfig(next: VoiceCfg): void {
  if (next.lang !== cfg.lang || next.name !== cfg.name) voice = undefined;
  cfg = next;
}

export const voiceConfig = (): VoiceCfg => cfg;

/** La voz que se usaría ahora (null = la del sistema). */
export function currentVoice(): SpeechSynthesisVoice | null {
  if (voice === undefined || voice === null) voice = pickVoice(listVoices(), cfg);
  return voice;
}

/**
 * Voz sintética en español con la configuración vigente. Silencioso si el navegador no la soporta.
 * `o` pisa la configuración solo para esta frase (la prueba de Ajustes, sin guardar todavía).
 */
export function say(text: string, o: Partial<VoiceCfg> = {}): void {
  const s = synth();
  if (!s) return;
  try {
    const c = { ...cfg, ...o };
    const v = o.lang !== undefined || o.name !== undefined ? pickVoice(listVoices(), c) : currentVoice();
    const u = new SpeechSynthesisUtterance(text);
    u.lang = requestLang(c, v);
    if (v) u.voice = v;
    u.rate = c.rate;
    u.pitch = c.pitch;
    u.volume = c.volume;
    s.cancel();
    s.speak(u);
  } catch {
    /* sin voz */
  }
}

export const vibrate = (pattern: number | number[]) => {
  try {
    navigator.vibrate?.(pattern);
  } catch {
    /* no soportado */
  }
};
