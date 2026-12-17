import { describe, expect, it } from 'vitest';
import { dropNotice, pushNotice, type Notice } from './queue';

const n = (id: string, key?: string): Notice => ({ id, key, tone: 'ok', title: id, ts: 0, ms: 1000 });

describe('cola de avisos', () => {
  it('más nuevo arriba y máximo visible', () => {
    let l: Notice[] = [];
    for (const id of ['a', 'b', 'c', 'd']) l = pushNotice(l, n(id));
    expect(l.map((x) => x.id)).toEqual(['d', 'c', 'b']);
  });
  it('misma clave reemplaza', () => {
    let l = pushNotice([], n('a', 'agua'));
    l = pushNotice(l, n('b'));
    l = pushNotice(l, n('c', 'agua'));
    expect(l.map((x) => x.id)).toEqual(['c', 'b']);
  });
  it('quitar', () => {
    expect(dropNotice([n('a'), n('b')], 'a').map((x) => x.id)).toEqual(['b']);
  });
});
