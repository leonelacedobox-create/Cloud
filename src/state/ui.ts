import { STORAGE_KEYS } from '@/config/app';
import { isTabId, type TabId } from '@/components/nav/tabs';
import { createPersistedStore } from '@/core/storage/persisted';
import { parseLog, parseSession, type FocusEntry, type FocusSession } from '@/core/focus/focus';
import { DEFAULT_FILTER, parseFilter, type RunFilter } from '@/core/history/filter';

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
  /** filtros y orden de la lista de carreras */
  runFilter: RunFilter;
  /** última versión de la app que el operador ya vio (para anunciar novedades una sola vez) */
  appSeen: AppRef | null;
  /** la última actualización anunciada: de qué versión venía y cuándo */
  lastUpdate: { from: AppRef; to: AppRef; at: string } | null;
}

export interface AppRef {
  version: string;
  campaign: number;
}

const parseRef = (v: unknown): AppRef | null => {
  const r = v as { version?: unknown; campaign?: unknown } | null;
  return r && typeof r.version === 'string' && /^\d+(\.\d+)+$/.test(r.version) && Number.isInteger(r.campaign) && (r.campaign as number) >= 1
    ? { version: r.version, campaign: r.campaign as number }
    : null;
};
const parseUpdate = (v: unknown): UiState['lastUpdate'] => {
  const r = v as { from?: unknown; to?: unknown; at?: unknown } | null;
  const from = parseRef(r?.from);
  const to = parseRef(r?.to);
  return from && to && typeof r?.at === 'string' ? { from, to, at: r.at } : null;
};

export type HistoryView = 'runs' | 'analysis' | 'calendar';

export const uiStore = createPersistedStore<UiState>({
  key: STORAGE_KEYS.ui,
  version: 1,
  initial: { tab: 'hud', lastBackup: null, installDismissed: false, historyView: 'runs', weighAlerted: null, auditNotified: null, patchesSeen: null, focus: null, focusLog: [], runFilter: DEFAULT_FILTER, appSeen: null, lastUpdate: null },
  parse: (d) => {
    const r = d as { tab?: unknown; lastBackup?: unknown; installDismissed?: unknown; historyView?: unknown; weighAlerted?: unknown; auditNotified?: unknown; patchesSeen?: unknown; focus?: unknown; focusLog?: unknown; runFilter?: unknown; appSeen?: unknown; lastUpdate?: unknown } | null;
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
      runFilter: parseFilter(r.runFilter),
      appSeen: parseRef(r.appSeen),
      lastUpdate: parseUpdate(r.lastUpdate),
    };
  },
});

export const markBackup = (iso: string) => uiStore.set((s) => ({ ...s, lastBackup: iso }));

export const setTab = (tab: TabId) => uiStore.set((s) => ({ ...s, tab }));

export const dismissInstall = () => uiStore.set((s) => ({ ...s, installDismissed: true }));
export const setHistoryView = (v: HistoryView) => uiStore.set((s) => ({ ...s, historyView: v }));
export const setRunFilter = (p: Partial<RunFilter>) => uiStore.set((s) => ({ ...s, runFilter: { ...s.runFilter, ...p } }));
/** limpia los filtros; el orden elegido se queda */
export const clearRunFilter = () => uiStore.set((s) => ({ ...s, runFilter: { ...DEFAULT_FILTER, sort: s.runFilter.sort } }));
export const markWeighAlerted = (day: string) => uiStore.set((s) => ({ ...s, weighAlerted: day }));
