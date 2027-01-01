import type { MuscleGroup, WeightUnit } from '../types/gym';

/* -------------------------------------------------------------------------- */
/* Frases (funciones puras)                                                   */
/* -------------------------------------------------------------------------- */

const UNITS = {
  kg: { one: 'un kilo', many: 'kilos' },
  lb: { one: 'una libra', many: 'libras' },
} as const;

function quantity(value: number, one: string, many: string): string {
  if (value === 1) return one;
  // Coma decimal: "62,5" se lee "sesenta y dos coma cinco".
  const text = String(Math.round(value * 100) / 100).replace('.', ',');
  return `${text} ${many}`;
}

const seconds = (value: number) => quantity(value, 'un segundo', 'segundos');

export interface SetAnnouncement {
  setNumber: number;
  machineName: string;
  muscleGroup: MuscleGroup;
  /** Ya convertido a `unit`. */
  weight: number;
  unit: WeightUnit;
  /** Minutos si el grupo es 'Cardio'. */
  reps: number;
}

export const phrases = {
  setStart({ setNumber, machineName, muscleGroup, weight, unit, reps }: SetAnnouncement): string {
    const target = [
      weight > 0 ? quantity(weight, UNITS[unit].one, UNITS[unit].many) : null,
      muscleGroup === 'Cardio'
        ? quantity(reps, 'un minuto', 'minutos')
        : quantity(reps, 'una repetición', 'repeticiones'),
    ].filter(Boolean);
    return `Serie ${setNumber} de ${machineName}. ${target.join(', ')}.`;
  },
  setComplete: (restSeconds: number) =>
    restSeconds > 0
      ? `Serie completada. Descansa ${seconds(restSeconds)}.`
      : 'Serie completada.',
  tenSecondsLeft: () => 'Prepárate, 10 segundos.',
  lastFiveSeconds: () => 'Últimos 5 segundos.',
  /** Fin del descanso cuando además se cambia de máquina. */
  restOverNewMachine: (set: SetAnnouncement): string => `¡Tiempo! ${phrases.setStart(set)}`,
  restOver: (nextSet: number) => `¡Tiempo! Comienza la serie ${nextSet}.`,
  machineChange: (nextMachineName: string) =>
    `Ejercicio finalizado. Pasa a: ${nextMachineName}.`,
  workoutComplete: () => '¡Entrenamiento completado! Buen trabajo.',
  cardioStart: (minutes: number) => `Empieza. ${quantity(minutes, 'Un minuto', 'minutos')}.`,
  cardioHalf: () => 'Vas por la mitad.',
  cardioLastMinute: () => 'Último minuto.',
  newRecord: (machineNames: string[]) => `¡Nuevo récord en ${machineNames.join(' y en ')}!`,
  voiceOn: () => 'Voz activada.',
  test: () => 'Hola, soy tu guía de entrenamiento. La voz funciona correctamente.',
};

export type RestCue = 'ten' | 'five' | 'end';

/**
 * Aviso que corresponde al pasar de `previous` a `current` segundos restantes.
 * Detecta el cruce del umbral en lugar de comparar con un valor exacto: así no
 * se pierde ningún aviso si el navegador ralentiza el temporizador o si el
 * usuario pulsa -15s, y +15s vuelve a habilitar los avisos.
 */
export function getRestCue(previous: number, current: number): RestCue | null {
  if (previous > 0 && current <= 0) return 'end';
  // Con menos de 4 segundos reales el aviso ya sería falso; se espera al final.
  if (previous > 5 && current <= 5) return current >= 4 ? 'five' : null;
  if (previous > 10 && current <= 10) return current >= 9 ? 'ten' : null;
  return null;
}

export type CardioCue = 'half' | 'minute' | 'five';

/** Igual que getRestCue, para la cuenta atrás de una serie de cardio. */
export function getCardioCue(previous: number, current: number, total: number): CardioCue | null {
  if (previous > 5 && current <= 5) return current >= 4 ? 'five' : null;
  if (total > 60 && previous > 60 && current <= 60) return current >= 55 ? 'minute' : null;
  const half = total / 2;
  if (total >= 240 && previous > half && current <= half) return current >= half - 5 ? 'half' : null;
  return null;
}

/* -------------------------------------------------------------------------- */
/* Motor de voz                                                               */
/* -------------------------------------------------------------------------- */

export interface VoiceSettings {
  enabled: boolean;
  /** `voiceURI` elegida; null = mejor voz en español disponible. */
  voiceURI: string | null;
  /** Velocidad, de 0.5 a 2. */
  rate: number;
}

export const DEFAULT_VOICE_SETTINGS: VoiceSettings = {
  enabled: true,
  voiceURI: null,
  rate: 1,
};

export const MIN_RATE = 0.5;
export const MAX_RATE = 2;

const synth: SpeechSynthesis | null =
  typeof window !== 'undefined' && 'speechSynthesis' in window ? window.speechSynthesis : null;

export const isVoiceSupported = synth !== null;

let settings: VoiceSettings = DEFAULT_VOICE_SETTINGS;

// Chrome puede recolectar un utterance en curso y cortar la voz o perder sus
// eventos: se conserva una referencia hasta que termina.
const activeUtterances = new Set<SpeechSynthesisUtterance>();

export function configureVoice(next: Partial<VoiceSettings>): void {
  const merged = { ...settings, ...next };
  settings = { ...merged, rate: Math.min(MAX_RATE, Math.max(MIN_RATE, merged.rate)) };
  if (!settings.enabled) stopSpeaking();
}

/** Voces en español. Primero las locales, que funcionan sin conexión. */
export function getSpanishVoices(): SpeechSynthesisVoice[] {
  if (!synth) return [];
  return synth
    .getVoices()
    .filter((voice) => /^es([-_]|$)/i.test(voice.lang))
    .sort(
      (a, b) =>
        Number(b.localService) - Number(a.localService) || a.name.localeCompare(b.name, 'es'),
    );
}

/** Las voces cargan de forma asíncrona. Devuelve la función para desuscribirse. */
export function onVoicesChanged(listener: () => void): () => void {
  // Safari antiguo no implementa addEventListener en speechSynthesis.
  if (!synth?.addEventListener) return () => {};
  synth.addEventListener('voiceschanged', listener);
  return () => synth.removeEventListener('voiceschanged', listener);
}

export interface SpeakOptions {
  /** true: espera a que termine lo anterior. false (por defecto): lo interrumpe. */
  queue?: boolean;
  /** Habla aunque la voz esté desactivada (botón "Probar voz"). */
  force?: boolean;
}

export function speak(text: string, { queue = false, force = false }: SpeakOptions = {}): void {
  if (!synth || (!settings.enabled && !force)) return;

  if (!queue && (synth.speaking || synth.pending)) stopSpeaking();

  const voices = getSpanishVoices();
  const voice = voices.find((v) => v.voiceURI === settings.voiceURI) ?? voices[0];

  const utterance = new SpeechSynthesisUtterance(text);
  utterance.lang = voice?.lang ?? 'es-ES';
  if (voice) utterance.voice = voice;
  utterance.rate = settings.rate;

  const release = () => activeUtterances.delete(utterance);
  utterance.onend = release;
  utterance.onerror = release;
  activeUtterances.add(utterance);

  // Chrome en Android puede quedar en pausa tras volver de segundo plano.
  synth.resume();
  synth.speak(utterance);
}

export function stopSpeaking(): void {
  synth?.cancel();
  activeUtterances.clear();
}
