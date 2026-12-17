import { STORAGE_KEYS } from '@/config/app';
import { isTabId, type TabId } from '@/components/nav/tabs';
import { createPersistedStore } from '@/core/storage/persisted';
import { parseLog, parseSession, type FocusEntry, type FocusSession } from '@/core/focus/focus';

export interface UiState {
  tab: TabId;
  /** ISO del último respaldo exportado */
  lastBackup: string | null;
  /** el operador cerró la tarjeta «Instalá la app» del HUD */
  installDismissed: boolean;
  /** vista del Historial */
  historyView: HistoryView;
  /** último día en que saltó la alerta de pesaje (una por día) */
  weighAlerted: string | null;
  /** último día en que la auditoría automática avisó problemas */
  auditNotified: string | null;
  /** parches ya anunciados (null = nunca se revisó: el primer chequeo no hace catarata de avisos) */
  patchesSeen: string[] | null;
  /** bloque de enfoque en curso */
  focus: FocusSession | null;
  /** bloques de enfoque terminados o abandonados */
  focusLog: FocusEntry[];
}

export type HistoryView = 'runs' | 'analysis' | 'calendar';

export const uiStore = createPersistedStore<UiState>({
  key: STORAGE_KEYS.ui,
  version: 1,
  initial: { tab: 'hud', lastBackup: null, installDismissed: false, historyView: 'runs', weighAlerted: null, auditNotified: null, patchesSeen: null, focus: null, focusLog: [] },
  parse: (d) => {
    const r = d as { tab?: unknown; lastBackup?: unknown; installDismissed?: unknown; historyView?: unknown; weighAlerted?: unknown; auditNotified?: unknown; patchesSeen?: unknown; focus?: unknown; focusLog?: unknown } | null;
    if (!isTabId(r?.tab)) return null;
    return {
      tab: r.tab,
      lastBackup: typeof r.lastBackup === 'string' ? r.lastBackup : null,
      installDismissed: r.installDismissed === true,
      historyView: r.historyView === 'analysis' || r.historyView === 'calendar' ? r.historyView : 'runs',
      weighAlerted: typeof r.weighAlerted === 'string' ? r.weighAlerted : null,
      auditNotified: typeof r.auditNotified === 'string' ? r.auditNotified : null,
      patchesSeen: Array.isArray(r.patchesSeen) ? r.patchesSeen.filter((x): x is string => typeof x === 'string') : null,
      focus: parseSession(r.focus),
      focusLog: parseLog(r.focusLog),
    };
  },
});

export const markBackup = (iso: string) => uiStore.set((s) => ({ ...s, lastBackup: iso }));

export const setTab = (tab: TabId) => uiStore.set((s) => ({ ...s, tab }));

export const dismissInstall = () => uiStore.set((s) => ({ ...s, installDismissed: true }));
export const setHistoryView = (v: HistoryView) => uiStore.set((s) => ({ ...s, historyView: v }));
export const markWeighAlerted = (day: string) => uiStore.set((s) => ({ ...s, weighAlerted: day }));
