import { STORAGE_KEYS } from '@/config/app';
import { isTabId, type TabId } from '@/components/nav/tabs';
import { createPersistedStore } from '@/core/storage/persisted';

export interface UiState {
  tab: TabId;
}

export const uiStore = createPersistedStore<UiState>({
  key: STORAGE_KEYS.ui,
  version: 1,
  initial: { tab: 'hud' },
  parse: (d) => {
    const tab = (d as { tab?: unknown } | null)?.tab;
    return isTabId(tab) ? { tab } : null;
  },
});

export const setTab = (tab: TabId) => uiStore.set((s) => ({ ...s, tab }));
