import { describe, expect, it } from 'vitest';
import { clampTo, parseVoiceCfg, pickVoice, RATE, rateWord, requestLang, spanishVoices, voiceLabel, type VoiceLike } from './voice';

const V: VoiceLike[] = [
  { name: 'Samantha', lang: 'en-US', localService: true, default: true },
  { name: 'Mónica', lang: 'es-ES', localService: true },
  { name: 'Google español', lang: 'es-ES', localService: false },
  { name: 'Paulina', lang: 'es-MX', localService: true },
  { name: 'Google español de Estados Unidos', lang: 'es-US', localService: false },
  { name: 'Diego', lang: 'es_AR', localService: true },
];

describe('voz del comandante', () => {
  it('ordena las voces en español: el acento pedido, después locales antes que en red; descarta las otras', () => {
    expect(spanishVoices(V, 'auto').map((v) => v.name)).toEqual(['Diego', 'Paulina', 'Mónica', 'Google español de Estados Unidos', 'Google español']);
    expect(spanishVoices(V, 'es-ES').map((v) => v.name)).toEqual(['Mónica', 'Google español', 'Paulina', 'Diego', 'Google español de Estados Unidos']);
    expect(spanishVoices(V, 'es-MX')[0]!.name).toBe('Paulina');
    expect(spanishVoices([{ name: 'Alex', lang: 'en-US' }], 'auto')).toEqual([]);
  });

  it('respeta la voz elegida si sigue instalada; si no, la mejor del acento', () => {
    expect(pickVoice(V, { lang: 'auto', name: 'Mónica' })!.name).toBe('Mónica');
    expect(pickVoice(V, { lang: 'es-MX', name: 'Borrada' })!.name).toBe('Paulina');
    // una voz en inglés con ese nombre no se usa nunca
    expect(pickVoice(V, { lang: 'es-ES', name: 'Samantha' })!.name).toBe('Mónica');
    expect(pickVoice([], { lang: 'auto', name: '' })).toBeNull();
  });

  it('pide el idioma de la voz o, sin voces, el del acento', () => {
    expect(requestLang({ lang: 'es-MX' }, V[5]!)).toBe('es-AR');
    expect(requestLang({ lang: 'es-ES' }, null)).toBe('es-ES');
    expect(requestLang({ lang: 'auto' }, null)).toBe('es-AR');
  });

  it('acota velocidad, tono y volumen al paso y al rango', () => {
    expect(clampTo(1.27, RATE)).toBe(1.25);
    expect(clampTo(9, RATE)).toBe(1.6);
    expect(clampTo(0.1, RATE)).toBe(0.7);
    expect(clampTo('rápido', RATE)).toBe(RATE.def);
    expect(parseVoiceCfg({ lang: 'fr-FR', name: 42, rate: NaN, pitch: 2, volume: 0 })).toEqual({ lang: 'auto', name: '', rate: 1.05, pitch: 1.4, volume: 0.3 });
  });

  it('etiquetas legibles', () => {
    expect(voiceLabel(V[2]!)).toBe('Google español · España · en red');
    expect(voiceLabel({ name: 'Diego (Enhanced)', lang: 'es_AR', localService: true })).toBe('Diego · Argentina');
    expect(voiceLabel({ name: 'X', lang: 'es' })).toBe('X · Español');
    expect([0.7, 0.9, 1.05, 1.3, 1.6].map(rateWord)).toEqual(['Pausada', 'Calma', 'Normal', 'Rápida', 'Ráfaga']);
  });
});
