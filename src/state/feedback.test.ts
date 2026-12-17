import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { buzz, feedback, resetFeedbackGate } from './feedback';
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
    buzz('setDone');
    expect(vib).not.toHaveBeenCalled();
    feedback('alert', { now: 1010, force: true });
    expect(vib).toHaveBeenCalledTimes(1);
  });
  it('silentHaptic no vibra', () => {
    feedback('tap', { now: 1000, silentHaptic: true });
    expect(vib).not.toHaveBeenCalled();
  });
  it('cada evento con su patrón; carrera sigue «vibración en carrera»', () => {
    expect(buzz('km')).toEqual([200, 100, 200]);
    expect(vib).toHaveBeenLastCalledWith([200, 100, 200]);
    settingsStore.set((s) => ({ ...s, hapticMap: { km: 'largo' }, hapticGain: 'strong' }));
    expect(buzz('km')).toEqual([750]);
    settingsStore.set((s) => ({ ...s, vibrate: false }));
    expect(buzz('km')).toEqual([]);
    expect(buzz('setDone')).toEqual([180]); // entrenamiento sigue la háptica general
    settingsStore.set((s) => ({ ...s, hapticMap: { setDone: 'off' } }));
    vib.mockReset();
    expect(buzz('setDone')).toEqual([]);
    expect(vib).not.toHaveBeenCalled();
  });
});
