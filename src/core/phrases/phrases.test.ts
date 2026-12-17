import { describe, expect, it } from 'vitest';
import { checkPhrase, cleanMotto, EMPTY_PHRASES, parsePhrases, poolOf, PHRASE_MAX, PHRASES_PER_KIND } from './phrases';

describe('frases propias', () => {
  it('valida largo, duplicados (sin importar mayúsculas) y tope', () => {
    expect(checkPhrase('  Sin   pausa.  ', [])).toEqual({ ok: true, text: 'Sin pausa.' });
    expect(checkPhrase('no', [])).toMatchObject({ ok: false });
    expect(checkPhrase('x'.repeat(PHRASE_MAX + 1), [])).toMatchObject({ ok: false });
    expect(checkPhrase('sin pausa.', ['Sin pausa.'])).toEqual({ ok: false, error: 'Ya la tenés.' });
    expect(checkPhrase('Otra más', Array.from({ length: PHRASES_PER_KIND }, (_, i) => `f${i}xx`))).toMatchObject({ ok: false });
  });
  it('pool: mezcla, solo mías, y sin mías vuelven las del sistema', () => {
    expect(poolOf(['a', 'b'], ['c'], 'mix')).toEqual(['a', 'b', 'c']);
    expect(poolOf(['a', 'b'], ['c'], 'mine')).toEqual(['c']);
    expect(poolOf(['a', 'b'], [], 'mine')).toEqual(['a', 'b']);
  });
  it('lema: limpio, en mayúsculas y corto', () => {
    expect(cleanMotto('  no  negocio   ')).toBe('NO NEGOCIO');
    expect(cleanMotto('x'.repeat(40))).toHaveLength(24);
  });
  it('parse tolera basura y completa categorías', () => {
    expect(parsePhrases(null)).toBeNull();
    expect(parsePhrases({})).toEqual(EMPTY_PHRASES);
    expect(parsePhrases({ mine: { behind: ['Corré {km} km.', 3, 'x'], raro: ['y'] }, mode: 'mine', motto: 'acero' })).toEqual({
      mine: { behind: ['Corré {km} km.'], ahead: [], on: [], craving: [] },
      mode: 'mine',
      motto: 'ACERO',
    });
  });
});
