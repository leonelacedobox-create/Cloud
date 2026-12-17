import { say } from '@/core/audio/speech';
import { appendLog, closeSession, focusProgress, type FocusEntry, type FocusMinutes } from '@/core/focus/focus';
import { createStore } from '@/core/store/store';
import { feedback } from './feedback';
import { dismiss, noticesStore, notify, setNotifyGate } from './notify';
import { settingsStore } from './settings';
import { setTab, uiStore } from './ui';

/** Resumen del bloque recién cerrado (se muestra hasta que el operador lo cierra). */
export const focusSummaryStore = createStore<(FocusEntry & { muted: number; minutes: FocusMinutes }) | null>(null);

/** Una sesión que terminó hace más de esto (respaldo viejo, app cerrada días) se descarta sin contarla. */
export const STALE_SESSION_MS = 12 * 3600_000;

export function startFocus(minutes: FocusMinutes = settingsStore.get().focusMin, now = Date.now()) {
  focusSummaryStore.set(null);
  setTab('hud');
  uiStore.set((s) => ({ ...s, focus: { startedAt: now, minutes, leaves: 0, muted: 0 } }));
  // lo que ya estaba en pantalla y no es crítico se va (sigue en la campana si se había guardado)
  if (settingsStore.get().focusSilence) for (const n of noticesStore.get()) if (n.tone !== 'alert') dismiss(n.id);
  feedback('confirm');
}

/** Cierra el bloque en curso: cumplido si llegó al final, abandonado si no. */
export function endFocus(now = Date.now()): FocusEntry | null {
  const s = uiStore.get().focus;
  if (!s) return null;
  const e = closeSession(s, now);
  uiStore.set((u) => ({ ...u, focus: null, focusLog: appendLog(u.focusLog, e) }));
  focusSummaryStore.set({ ...e, muted: s.muted, minutes: s.minutes });
  if (e.done) {
    feedback('success');
    if (settingsStore.get().voice) say('Bloque de enfoque cumplido. Así se hace.');
  } else {
    notify({ tone: 'alert', title: 'Bloque abandonado', body: `Aguantaste ${e.min} de ${s.minutes} min. El próximo, hasta el final.`, log: true });
  }
  return e;
}

/** Revisa si el bloque llegó al final (o quedó viejo). Devuelve true si lo cerró. */
export function checkFocus(now = Date.now()): boolean {
  const s = uiStore.get().focus;
  if (!s) return false;
  const p = focusProgress(s, now);
  if (!p.done) return false;
  if (now - (s.startedAt + s.minutes * 60_000) > STALE_SESSION_MS) {
    uiStore.set((u) => ({ ...u, focus: null }));
    return true;
  }
  endFocus(now);
  return true;
}

export const closeFocusSummary = () => focusSummaryStore.set(null);

/** Silencio de avisos menores y conteo de salidas de la app mientras dura el bloque. */
export function startFocusWatch() {
  setNotifyGate((i) => {
    const s = uiStore.get().focus;
    if (!s || i.tone === 'alert' || !settingsStore.get().focusSilence) return false;
    uiStore.set((u) => (u.focus ? { ...u, focus: { ...u.focus, muted: u.focus.muted + 1 } } : u));
    return true;
  });
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'hidden') {
      uiStore.set((u) => (u.focus && !focusProgress(u.focus, Date.now()).done ? { ...u, focus: { ...u.focus, leaves: u.focus.leaves + 1 } } : u));
    } else checkFocus();
  });
  checkFocus();
}
