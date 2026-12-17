import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore } from '@/core/storage/persisted';

/** Preferencias del operador. Agregar campos con default: los viejos se completan solos. */
export interface Settings {
  mapInRun: boolean;
  autoPause: boolean;
  voice: boolean;
  beep: boolean;
  vibrate: boolean;
}

export const DEFAULT_SETTINGS: Settings = {
  mapInRun: true,
  autoPause: false,
  voice: true,
  beep: true,
  vibrate: true,
};

export const settingsStore = createPersistedStore<Settings>({
  key: STORAGE_KEYS.settings,
  version: 1,
  initial: DEFAULT_SETTINGS,
  parse: (d) => {
    if (typeof d !== 'object' || d === null) return null;
    const out = { ...DEFAULT_SETTINGS };
    for (const k of Object.keys(DEFAULT_SETTINGS) as (keyof Settings)[]) {
      const v = (d as Record<string, unknown>)[k];
      if (typeof v === typeof DEFAULT_SETTINGS[k]) (out as Record<string, unknown>)[k] = v;
    }
    return out;
  },
});

export const setSetting = <K extends keyof Settings>(k: K, v: Settings[K]) => settingsStore.set((s) => ({ ...s, [k]: v }));
