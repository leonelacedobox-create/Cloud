import { afterEach, describe, expect, it } from 'vitest';
import { isNativeApp } from './displayMode';

const g = globalThis as Record<string, unknown>;
const saved = g.window;
afterEach(() => {
  g.window = saved;
});

describe('isNativeApp', () => {
  it('sólo dentro de la app Android (Capacitor nativo)', () => {
    g.window = undefined;
    expect(isNativeApp()).toBe(false);
    g.window = {};
    expect(isNativeApp()).toBe(false);
    g.window = { Capacitor: { isNativePlatform: () => false } };
    expect(isNativeApp()).toBe(false);
    g.window = { Capacitor: {} };
    expect(isNativeApp()).toBe(false);
    g.window = { Capacitor: { isNativePlatform: () => true } };
    expect(isNativeApp()).toBe(true);
  });
});
