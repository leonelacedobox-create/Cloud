import { describe, expect, it } from 'vitest';
import { DEFAULT_SETTINGS, settingsStore } from './settings';

describe('settings', () => {
  it('arranca con valores por defecto', () => {
    expect(settingsStore.get()).toEqual(DEFAULT_SETTINGS);
  });
});
