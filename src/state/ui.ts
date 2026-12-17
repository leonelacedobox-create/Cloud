import { STORAGE_KEYS } from '@/config/app';
import { isTabId, type TabId } from '@/components/nav/tabs';
import { createPersistedStore } from '@/core/storage/persisted';

export interface UiState {
  tab: TabId;
  /** ISO del último respaldo exportado */
  lastBackup: string | null;
  /** el operador cerró la tarjeta «Instalá la app» del HUD */
  installDismissed: boolean;
}

export const uiStore = createPersistedStore<UiState>({
  key: STORAGE_KEYS.ui,
  version: 1,
  initial: { tab: 'hud', lastBackup: null, installDismissed: false },
  parse: (d) => {
    const r = d as { tab?: unknown; lastBackup?: unknown; installDismissed?: unknown } | null;
    if (!isTabId(r?.tab)) return null;
    return { tab: r.tab, lastBackup: typeof r.lastBackup === 'string' ? r.lastBackup : null, installDismissed: r.installDismissed === true };
  },
});

export const markBackup = (iso: string) => uiStore.set((s) => ({ ...s, lastBackup: iso }));

export const setTab = (tab: TabId) => uiStore.set((s) => ({ ...s, tab }));

export const dismissInstall = () => uiStore.set((s) => ({ ...s, installDismissed: true }));
