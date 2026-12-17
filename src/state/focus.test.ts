import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { checkFocus, endFocus, focusSummaryStore, startFocus, startFocusWatch, STALE_SESSION_MS } from './focus';
import { noticesStore, notify } from './notify';
import { DEFAULT_SETTINGS, settingsStore } from './settings';
import { uiStore } from './ui';

describe('enfoque total (estado)', () => {
  const listeners: Record<string, () => void> = {};
  beforeEach(() => {
    vi.stubGlobal('navigator', { vibrate: vi.fn() });
    vi.stubGlobal('document', { visibilityState: 'visible', addEventListener: (t: string, fn: () => void) => (listeners[t] = fn) });
    settingsStore.set({ ...DEFAULT_SETTINGS, voice: false });
    uiStore.set((u) => ({ ...u, focus: null, focusLog: [] }));
    noticesStore.set([]);
    focusSummaryStore.set(null);
    startFocusWatch();
  });
  afterEach(() => vi.unstubAllGlobals());

  it('silencia avisos menores (y los cuenta); las alertas saltan; sin bloque, todo salta', () => {
    startFocus(25, 1000);
    notify({ tone: 'ok', title: 'Logro' });
    notify({ tone: 'active', title: 'Agua' });
    expect(noticesStore.get()).toHaveLength(0);
    expect(uiStore.get().focus?.muted).toBe(2);
    notify({ tone: 'alert', title: 'Crítico' });
    expect(noticesStore.get().map((n) => n.title)).toEqual(['Crítico']);
    settingsStore.set({ ...settingsStore.get(), focusSilence: false });
    notify({ tone: 'ok', title: 'Con silencio apagado' });
    expect(noticesStore.get()).toHaveLength(2);
  });

  it('al empezar se van los avisos menores que ya estaban en pantalla; las alertas quedan', () => {
    notify({ tone: 'active', title: 'Nueva campaña' });
    notify({ tone: 'alert', title: 'Hora de pesarte' });
    startFocus(25);
    expect(noticesStore.get().map((n) => n.title)).toEqual(['Hora de pesarte']);
  });

  it('cuenta las salidas de la app y cierra cumplido al llegar al final', () => {
    const t0 = Date.now();
    startFocus(15, t0);
    (document as { visibilityState: string }).visibilityState = 'hidden';
    listeners.visibilitychange!();
    expect(uiStore.get().focus?.leaves).toBe(1);
    expect(checkFocus(t0 + 10 * 60_000)).toBe(false);
    expect(checkFocus(t0 + 15 * 60_000)).toBe(true);
    expect(uiStore.get().focus).toBeNull();
    expect(uiStore.get().focusLog.at(-1)).toMatchObject({ min: 15, done: true, leaves: 1 });
    expect(focusSummaryStore.get()).toMatchObject({ done: true, minutes: 15 });
  });

  it('abandonar queda registrado; una sesión vieja (respaldo, días cerrada) se descarta sin contarla', () => {
    const t0 = Date.now();
    startFocus(25, t0);
    expect(endFocus(t0 + 5 * 60_000)).toMatchObject({ min: 5, done: false });
    expect(noticesStore.get().map((n) => n.title)).toContain('Bloque abandonado');
    startFocus(25, t0 - STALE_SESSION_MS - 30 * 60_000);
    expect(checkFocus(t0)).toBe(true);
    expect(uiStore.get().focusLog).toHaveLength(1);
  });
});
