import { beforeEach, describe, expect, it } from 'vitest';
import { initialRun } from '@/core/run/engine';
import { runStore } from './run';
import { lockRun, runLockStore, unlockRun } from './runLock';
import { setSetting } from './settings';

describe('bloqueo anti-toques', () => {
  beforeEach(() => {
    runStore.set(initialRun());
    unlockRun();
  });
  it('se bloquea y se libera a mano durante la carrera', () => {
    runStore.set({ ...initialRun(), status: 'running' });
    lockRun();
    expect(runLockStore.get()).toBe(true);
    runStore.set((s) => ({ ...s, status: 'paused' }));
    expect(runLockStore.get()).toBe(true); // en pausa sigue bloqueado
    unlockRun();
    expect(runLockStore.get()).toBe(false);
  });
  it('al terminar la carrera se libera solo', () => {
    runStore.set({ ...initialRun(), status: 'running' });
    lockRun();
    runStore.set((s) => ({ ...s, status: 'finished' }));
    expect(runLockStore.get()).toBe(false);
  });
  it('automático al largar si está activado', () => {
    setSetting('autoLock', true);
    runStore.set({ ...initialRun(), status: 'running' });
    expect(runLockStore.get()).toBe(true);
    setSetting('autoLock', false);
    runStore.set(initialRun());
    runStore.set({ ...initialRun(), status: 'running' });
    expect(runLockStore.get()).toBe(false);
  });
});
