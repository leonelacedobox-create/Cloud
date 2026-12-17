import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { feedback, haptic, resetFeedbackGate } from './feedback';
import { DEFAULT_SETTINGS, settingsStore } from './settings';

describe('feedback', () => {
  const vib = vi.fn();
  beforeEach(() => {
    vib.mockReset();
    vi.stubGlobal('navigator', { vibrate: vib });
    resetFeedbackGate();
    settingsStore.set({ ...DEFAULT_SETTINGS });
  });
  afterEach(() => vi.unstubAllGlobals());

  it('por defecto: sin sonido, con vibración', () => {
    expect(DEFAULT_SETTINGS.uiSound).toBe(false);
    feedback('success', { now: 1000 });
    expect(vib).toHaveBeenCalledTimes(1);
  });
  it('ráfagas del mismo tipo se agrupan', () => {
    feedback('alert', { now: 1000 });
    feedback('alert', { now: 1200 });
    feedback('success', { now: 1200 });
    feedback('alert', { now: 1400 });
    expect(vib).toHaveBeenCalledTimes(3);
  });
  it('el click deja pasar toques rápidos', () => {
    feedback('tap', { now: 1000 });
    feedback('tap', { now: 1050 });
    expect(vib).toHaveBeenCalledTimes(2);
  });
  it('háptica apagada: nada vibra, salvo «Probar»', () => {
    settingsStore.set((s) => ({ ...s, haptics: false }));
    feedback('alert', { now: 1000 });
    haptic(40);
    expect(vib).not.toHaveBeenCalled();
    feedback('alert', { now: 1010, force: true });
    expect(vib).toHaveBeenCalledTimes(1);
  });
  it('silentHaptic no vibra', () => {
    feedback('tap', { now: 1000, silentHaptic: true });
    expect(vib).not.toHaveBeenCalled();
  });
});
