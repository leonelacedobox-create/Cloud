import { describe, expect, it } from 'vitest';
import { parseTags, tagPaces, toggleTag } from './tags';

describe('etiquetas de carrera', () => {
  it('terreno exclusivo, clima acumulable', () => {
    let t = toggleTag([], 'asfalto');
    t = toggleTag(t, 'calor');
    t = toggleTag(t, 'tierra');
    expect(t).toEqual(['tierra', 'calor']);
    t = toggleTag(t, 'viento');
    expect(t).toEqual(['tierra', 'calor', 'viento']);
    expect(toggleTag(t, 'calor')).toEqual(['tierra', 'viento']);
  });
  it('limpia basura y repetidos', () => {
    expect(parseTags(['calor', 'x', 'asfalto', 'calor', 3])).toEqual(['asfalto', 'calor']);
    expect(parseTags('calor')).toEqual([]);
  });
  it('ritmo por etiqueta contra el resto', () => {
    const r = (km: number, pace: number, tags: string[] = []) => ({ distanceM: km * 1000, durationMs: km * pace * 1000, tags: parseTags(tags) });
    const res = tagPaces([r(5, 330, ['calor']), r(5, 340, ['calor']), r(5, 300), r(5, 310), r(0.5, 200, ['calor']), r(3, 320, ['lluvia'])]);
    const calor = res.find((x) => x.tag === 'calor')!;
    expect(calor.runs).toBe(2);
    expect(calor.paceS).toBe(335);
    expect(calor.vsRest).toBe(Math.round(335 - (5 * 300 + 5 * 310 + 3 * 320) / 13));
    expect(res.find((x) => x.tag === 'lluvia')).toBeUndefined(); // una sola carrera
  });
});
