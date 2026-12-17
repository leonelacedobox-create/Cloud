import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { changesBetween, novelty, parseChangelog, plain, searchChanges } from './changelog';

const MD = `# CHANGELOG

Intro con | una barra.

## Campaña 2 (0.0.1 → 1.0.0)

| Versión | Cambios |
|---|---|
| 0.0.10 | Diez: \`código\` y **negrita** |
| 0.0.9 | Nueve |
| 0.0.2 | Dos |

## Campaña 1 (0.0.1 → 0.0.99, candidata a 0.1.0)

| Versión | Cambios |
|---|---|
| 0.0.99 · Android | APK [instalable](docs/x.md) |
| 0.0.99 | Candidata |
| 0.0.1 | Shell |
`;

describe('registro de cambios (C2 0.0.84)', () => {
  it('lee secciones por campaña, versión, marca y texto limpio', () => {
    const l = parseChangelog(MD);
    expect(l.map((x) => [x.campaign, x.span, x.changes.length])).toEqual([[2, '0.0.1 → 1.0.0', 3], [1, '0.0.1 → 0.0.99, candidata a 0.1.0', 3]]);
    expect(l[0]!.changes[0]).toEqual({ campaign: 2, version: '0.0.10', tag: null, text: 'Diez: código y negrita' });
    expect(l[1]!.changes[0]).toEqual({ campaign: 1, version: '0.0.99', tag: 'Android', text: 'APK instalable' });
    expect(plain('a \\| b')).toBe('a | b');
  });
  it('el CHANGELOG real se lee entero: cada fila de tabla es un cambio', () => {
    const md = readFileSync('CHANGELOG.md', 'utf8');
    const rows = md.split('\n').filter((x) => /^\|\s*\d+\.\d+/.test(x)).length;
    const l = parseChangelog(md);
    expect(l.flatMap((x) => x.changes)).toHaveLength(rows);
    expect(l[0]!.campaign).toBeGreaterThanOrEqual(2);
    expect(l[0]!.changes.every((c) => c.text.length > 0)).toBe(true);
  });
  it('cambios entre dos versiones, con orden numérico (0.0.10 > 0.0.9)', () => {
    const l = parseChangelog(MD);
    expect(changesBetween(l, { version: '0.0.2', campaign: 2 }, { version: '0.0.10', campaign: 2 }).map((c) => c.version)).toEqual(['0.0.10', '0.0.9']);
    expect(changesBetween(l, { version: '0.0.9', campaign: 2 }, { version: '0.0.9', campaign: 2 })).toEqual([]);
  });
  it('búsqueda sin tildes, por palabras y por versión', () => {
    const all = parseChangelog(MD).flatMap((x) => x.changes);
    expect(searchChanges(all, 'CODIGO negrita').map((c) => c.version)).toEqual(['0.0.10']);
    expect(searchChanges(all, 'android').map((c) => c.tag)).toEqual(['Android']);
    expect(searchChanges(all, '0.0.99')).toHaveLength(2);
    expect(searchChanges(all, '  ')).toHaveLength(6);
  });
  it('qué anunciar al arrancar', () => {
    const cur = { version: '0.0.84', campaign: 2 };
    expect(novelty(null, null, cur, true)).toEqual({ kind: 'mark' }); // alta nueva
    expect(novelty(null, '0.0.80', cur, false)).toEqual({ kind: 'mark' }); // sin misión
    expect(novelty(null, '0.0.80', cur, true)).toEqual({ kind: 'update', from: { version: '0.0.80', campaign: 2 } }); // primera vez con el registro
    expect(novelty({ version: '0.0.84', campaign: 2 }, '0.0.84', cur, true)).toEqual({ kind: 'mark' });
    expect(novelty({ version: '0.0.83', campaign: 2 }, '0.0.83', cur, true)).toEqual({ kind: 'update', from: { version: '0.0.83', campaign: 2 } });
    expect(novelty({ version: '0.0.99', campaign: 1 }, '0.0.99', cur, true)).toEqual({ kind: 'skip' }); // campaña nueva
    expect(novelty({ version: '0.0.90', campaign: 2 }, null, cur, true)).toEqual({ kind: 'skip' }); // vuelta atrás
  });
});
