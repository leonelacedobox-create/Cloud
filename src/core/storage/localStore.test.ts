import { afterEach, describe, expect, it } from 'vitest';
import { getLocalStorage } from './localStore';

const g = globalThis as { window?: unknown };
afterEach(() => void delete g.window);

describe('localStorage disponible', () => {
  it('con la cuota llena (escribir lanza) igual se devuelve para leer', () => {
    const ls = { getItem: () => '{"v":1,"data":1}', setItem: () => { throw new DOMException('lleno', 'QuotaExceededError'); }, removeItem: () => {} };
    g.window = { localStorage: ls };
    expect(getLocalStorage()).toBe(ls);
  });
  it('si ni siquiera se puede acceder (bloqueado), null', () => {
    g.window = { get localStorage() { throw new DOMException('bloqueado', 'SecurityError'); } };
    expect(getLocalStorage()).toBeNull();
    delete g.window;
    expect(getLocalStorage()).toBeNull();
  });
});
