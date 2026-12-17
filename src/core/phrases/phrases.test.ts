import { describe, expect, it } from 'vitest';
import { checkPhrase, cleanMotto, EMPTY_PHRASES, fillPhrase, KIND_MARKERS, markersIn, parsePhrases, pickPhrase, poolOf, PHRASE_MAX, PHRASES_PER_KIND } from './phrases';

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
      mine: { behind: ['Corré {km} km.'], ahead: [], on: [], craving: [], slow: [], fast: [], goal: [] },
      off: [],
      mode: 'mine',
      motto: 'ACERO',
    });
  });

  it('marcadores: solo los de la categoría', () => {
    expect(markersIn('{seg} s y {seg} más {kg}')).toEqual(['seg', 'kg']);
    expect(checkPhrase('Vas {seg} lento', [], KIND_MARKERS.slow)).toEqual({ ok: true, text: 'Vas {seg} lento' });
    expect(checkPhrase('Vas {kgs} atrás', [], KIND_MARKERS.behind)).toEqual({ ok: false, error: 'Marcador desconocido: {kgs}. Acá valen {kg} y {km}.' });
    expect(checkPhrase('Meta {kg} hecha', [], KIND_MARKERS.goal)).toEqual({ ok: false, error: 'Esta categoría no lleva marcadores: sacá {kg}.' });
    // sin lista no se revisan (compatibilidad)
    expect(checkPhrase('Raro {x}', [])).toMatchObject({ ok: true });
  });
  it('relleno y elección estable', () => {
    expect(fillPhrase('{seg} s · {kg} kg · {otro}', { seg: '18', kg: '1.4' })).toBe('18 s · 1.4 kg · {otro}');
    expect(pickPhrase(['a', 'b', 'c'], 4)).toBe('b');
    expect(pickPhrase(['a', 'b', 'c'], -1)).toBe('c');
    expect(pickPhrase([], 3)).toBe('');
  });
  it('las del sistema calladas salen de la rotación; nunca queda vacía', () => {
    expect(poolOf(['a', 'b'], [], 'mix', ['a'])).toEqual(['b']);
    expect(poolOf(['a', 'b'], ['c'], 'mix', ['a', 'b'])).toEqual(['c']);
    expect(poolOf(['a', 'b'], [], 'mix', ['a', 'b'])).toEqual(['a', 'b']);
    expect(parsePhrases({ off: ['a', 'a', 3, ''] })!.off).toEqual(['a']);
  });
});
