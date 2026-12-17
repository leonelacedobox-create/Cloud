import { dec } from '@/core/format/number';
/** Voz del comandante: acento, voz concreta, velocidad, tono y volumen. Puro: no toca el navegador. */

export type VoiceLang = 'auto' | 'es-AR' | 'es-MX' | 'es-US' | 'es-ES';

export const VOICE_LANGS: readonly { id: VoiceLang; label: string; hint: string }[] = [
  { id: 'auto', label: 'Auto', hint: 'La mejor en español del equipo (rioplatense primero)' },
  { id: 'es-AR', label: 'Rioplatense', hint: 'Argentina / Uruguay' },
  { id: 'es-MX', label: 'Mexicano', hint: 'México' },
  { id: 'es-US', label: 'Latino', hint: 'Español de EE. UU.' },
  { id: 'es-ES', label: 'España', hint: 'Castellano' },
];

export const isVoiceLang = (v: unknown): v is VoiceLang => VOICE_LANGS.some((l) => l.id === v);

/** Orden de preferencia de cada acento cuando el pedido no está instalado. */
const FALLBACK: Record<VoiceLang, string[]> = {
  auto: ['es-AR', 'es-UY', 'es-US', 'es-419', 'es-MX', 'es-ES'],
  'es-AR': ['es-AR', 'es-UY', 'es-419', 'es-US', 'es-MX', 'es-ES'],
  'es-MX': ['es-MX', 'es-419', 'es-US', 'es-AR', 'es-ES'],
  'es-US': ['es-US', 'es-419', 'es-MX', 'es-AR', 'es-ES'],
  'es-ES': ['es-ES', 'es-419', 'es-US', 'es-MX', 'es-AR'],
};

export const RATE = { min: 0.7, max: 1.6, step: 0.05, def: 1.05 } as const;
export const PITCH = { min: 0.7, max: 1.4, step: 0.05, def: 1 } as const;
export const VOLUME = { min: 0.3, max: 1, step: 0.05, def: 1 } as const;

export interface VoiceCfg {
  lang: VoiceLang;
  /** nombre exacto de la voz elegida ('' = automática según el acento) */
  name: string;
  rate: number;
  pitch: number;
  volume: number;
}

export const DEFAULT_VOICE: VoiceCfg = { lang: 'auto', name: '', rate: RATE.def, pitch: PITCH.def, volume: VOLUME.def };

/** Lo mínimo que hace falta de SpeechSynthesisVoice (también lo cumplen las voces del puente de Android). */
export interface VoiceLike {
  name: string;
  lang: string;
  localService?: boolean;
  default?: boolean;
}

const norm = (lang: string) => lang.replace('_', '-').toLowerCase();
const isSpanish = (v: VoiceLike) => norm(v.lang).startsWith('es');

/** Redondea al paso y acota al rango. NaN → el valor por defecto. */
export function clampTo(v: unknown, r: { min: number; max: number; step: number; def: number }): number {
  if (typeof v !== 'number' || !Number.isFinite(v)) return r.def;
  const n = Math.round(v / r.step) * r.step;
  return Math.round(Math.min(r.max, Math.max(r.min, n)) * 100) / 100;
}

/** Rango de preferencia de una voz para un acento (menor = mejor; Infinity = no es español). */
function rank(v: VoiceLike, lang: VoiceLang): number {
  if (!isSpanish(v)) return Infinity;
  const l = norm(v.lang);
  const order = FALLBACK[lang].map(norm);
  const i = order.indexOf(l);
  const base = i >= 0 ? i * 2 : order.length * 2;
  // el acento pedido a propósito manda; después, las voces en red (se callan sin datos en la calle) van detrás
  // de cualquier local; a igual acento, la del sistema primero
  const asked = lang !== 'auto' && i === 0 ? 0 : 200;
  return asked + (v.localService === false ? 100 : 0) + base + (v.default ? 0 : 1);
}

/** Voces en español, de la más indicada para el acento a la menos. */
export function spanishVoices<V extends VoiceLike>(voices: readonly V[], lang: VoiceLang = 'auto'): V[] {
  return voices
    .filter(isSpanish)
    .map((v, i) => ({ v, r: rank(v, lang), i }))
    .sort((a, b) => a.r - b.r || a.v.name.localeCompare(b.v.name) || a.i - b.i)
    .map((x) => x.v);
}

/** La voz a usar: la elegida por nombre si sigue instalada; si no, la mejor del acento. null = la del sistema. */
export function pickVoice<V extends VoiceLike>(voices: readonly V[], cfg: Pick<VoiceCfg, 'lang' | 'name'>): V | null {
  if (cfg.name) {
    const byName = voices.find((v) => v.name === cfg.name && isSpanish(v));
    if (byName) return byName;
  }
  return spanishVoices(voices, cfg.lang)[0] ?? null;
}

/** Idioma que se pide al sintetizador (sin voz elegida, el acento; en «auto», rioplatense). */
export function requestLang(cfg: Pick<VoiceCfg, 'lang'>, voice: VoiceLike | null): string {
  if (voice) return voice.lang.replace('_', '-');
  return cfg.lang === 'auto' ? 'es-AR' : cfg.lang;
}

const REGION: Record<string, string> = {
  AR: 'Argentina', UY: 'Uruguay', MX: 'México', US: 'EE. UU.', ES: 'España', CO: 'Colombia', CL: 'Chile', PE: 'Perú', VE: 'Venezuela', '419': 'Latinoamérica',
};

/** «Paulina · México · en red». */
export function voiceLabel(v: VoiceLike): string {
  const region = v.lang.replace('_', '-').split('-')[1]?.toUpperCase();
  const parts = [v.name.replace(/\s*\((?:[^)]*)\)\s*$/, '').trim() || v.name, region ? (REGION[region] ?? region) : 'Español'];
  if (v.localService === false) parts.push('en red');
  return parts.join(' · ');
}

/** «1,05×». */
export const rateLabel = (r: number) => `${dec(r, 2)}×`;

/** Descripción corta de la velocidad, para que se entienda sin escuchar. */
export function rateWord(r: number): string {
  if (r < 0.85) return 'Pausada';
  if (r < 1) return 'Calma';
  if (r <= 1.15) return 'Normal';
  if (r <= 1.35) return 'Rápida';
  return 'Ráfaga';
}

/** Frase de prueba: lo mismo que se oye al cerrar un km. */
export const VOICE_SAMPLE = 'Kilómetro 3. Ritmo 5 minutos 40. Sin excusas: seguí.';

export function parseVoiceCfg(d: Partial<Record<keyof VoiceCfg, unknown>>): VoiceCfg {
  return {
    lang: isVoiceLang(d.lang) ? d.lang : 'auto',
    name: typeof d.name === 'string' ? d.name.slice(0, 120) : '',
    rate: clampTo(d.rate, RATE),
    pitch: clampTo(d.pitch, PITCH),
    volume: clampTo(d.volume, VOLUME),
  };
}
