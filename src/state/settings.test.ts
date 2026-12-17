import { describe, expect, it } from 'vitest';
import { DEFAULT_SETTINGS, settingsStore } from './settings';

describe('settings', () => {
  it('arranca con valores por defecto', () => {
    expect(settingsStore.get()).toEqual(DEFAULT_SETTINGS);
  });
});

describe('escala de interfaz', () => {
  const scaleOf = (uiScale: unknown) => {
    const r = settingsStore.validate({ v: 1, data: { uiScale } });
    return r.status === 'ok' ? r.value.uiScale : null;
  };
  it('acepta solo 100/115/130', () => {
    expect(scaleOf(115)).toBe(115);
    expect(scaleOf(130)).toBe(130);
    expect(scaleOf(120)).toBe(100);
    expect(scaleOf('130')).toBe(100);
    expect(scaleOf(undefined)).toBe(100);
  });
});
