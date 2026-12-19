import { describe, expect, it } from 'vitest';
import { CHECKPOINTS, DEFAULT_EVAC } from './config';
import { beatAt, nextBeat, resolveStory, STORIES, STORY_IDS, storyEnd, storyOf, storyTitle } from './story';

describe('historias por la radio (C2 0.0.107)', () => {
  it('«Rotan»: al largar pasa a la que sigue, una por evacuación anotada; elegida o apagada no cambia', () => {
    const auto = { ...DEFAULT_EVAC, story: 'auto' as const };
    expect([0, 1, 2, 3, 4].map((n) => resolveStory(auto, n).story)).toEqual(['muestra', 'vuelo', 'faro', 'muestra', 'vuelo']);
    expect(resolveStory({ ...DEFAULT_EVAC, story: 'faro' }, 0).story).toBe('faro');
    expect(resolveStory({ ...DEFAULT_EVAC, story: 'off' }, 1).story).toBe('off');
    // la configuración guardada no se toca: se copia
    expect(auto.story).toBe('auto');
  });

  it('la historia de una evacuación: ninguna si está apagada; una «auto» de antes (sin resolver) toma una fija', () => {
    expect(storyOf({ ...DEFAULT_EVAC, story: 'off' }, 1)).toBeNull();
    expect(storyOf({ ...DEFAULT_EVAC, story: 'vuelo' }, 1)).toBe(STORIES.vuelo);
    const a = storyOf({ ...DEFAULT_EVAC, story: 'auto' }, 1_800_000_000_000);
    expect(a).not.toBeNull();
    expect(storyOf({ ...DEFAULT_EVAC, story: 'auto' }, 1_800_000_000_000)).toBe(a);
    expect(storyTitle('auto')).toBe('Rotan');
    expect(storyTitle('off')).toBe('Ninguna');
    expect(storyTitle('muestra')).toBe('La muestra');
  });

  it('capítulos en orden, lejos de los puntos de control y antes del final; frases cortas para la voz', () => {
    for (const id of STORY_IDS) {
      const s = STORIES[id];
      const ps = s.beats.map(([p]) => p);
      expect(ps).toEqual([...ps].sort((a, b) => a - b));
      for (const p of ps) {
        expect(p).toBeGreaterThan(0);
        expect(p).toBeLessThan(0.9);
        // a más de 4 % de un punto de control: no se pisan con «Punto de control»
        for (const cp of CHECKPOINTS) expect(Math.abs(p - cp)).toBeGreaterThan(0.04);
      }
      // unos 10 s de voz como mucho por frase
      for (const t of [s.intro, ...s.beats.map(([, x]) => x), s.extracted, s.caught]) expect(t.length).toBeLessThanOrEqual(140);
      expect(new Set(s.beats.map(([, x]) => x)).size).toBe(s.beats.length);
    }
  });

  it('cada capítulo se cuenta una vez; si un corte de GPS cruza varios de golpe, solo el último', () => {
    const s = STORIES.muestra;
    expect(beatAt(s, 0, 0.05)).toEqual({ text: null, next: 0 });
    const a = beatAt(s, 0, 0.13);
    expect(a).toEqual({ text: s.beats[0]![1], next: 1 });
    expect(beatAt(s, a.next, 0.2)).toEqual({ text: null, next: 1 });
    // de 0,2 a 0,62 de un salto: se cruzaron 0,35, 0,45 y 0,6; se cuenta solo el de 0,6
    expect(beatAt(s, 1, 0.62)).toEqual({ text: s.beats[3]![1], next: 4 });
    // nunca vuelve atrás
    expect(beatAt(s, 4, 0.1)).toEqual({ text: null, next: 4 });
    expect(beatAt(s, s.beats.length, 1)).toEqual({ text: null, next: s.beats.length });
    // al recuperar la app: lo ya pasado queda contado
    expect(nextBeat(s, 0)).toBe(0);
    expect(nextBeat(s, 0.5)).toBe(3);
    expect(nextBeat(s, 0.99)).toBe(s.beats.length);
  });

  it('final según cómo terminó: llegaste o te atraparon; abortada, sin final', () => {
    const s = STORIES.faro;
    expect(storyEnd(s, 'EXTRACTED')).toBe(s.extracted);
    expect(storyEnd(s, 'CAUGHT')).toBe(s.caught);
    expect(storyEnd(s, 'ABORTED')).toBeNull();
  });
});
