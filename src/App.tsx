import { useState } from 'react';
import { StatusBar } from '@/components/hud/StatusBar';
import { AppShell } from '@/components/layout/AppShell';
import { BottomNav } from '@/components/nav/BottomNav';
import type { TabId } from '@/components/nav/tabs';
import type { BootRecord } from '@/core/storage/bootRecord';
import { HistoryScreen } from '@/screens/history/HistoryScreen';
import { HudScreen } from '@/screens/hud/HudScreen';
import { RunScreen } from '@/screens/run/RunScreen';
import { SettingsScreen } from '@/screens/settings/SettingsScreen';
import { WeightScreen } from '@/screens/weight/WeightScreen';

export function App({ boot }: { boot: BootRecord | null }) {
  const [tab, setTab] = useState<TabId>('hud');

  return (
    <AppShell top={<StatusBar />} bottom={<BottomNav active={tab} onChange={setTab} />}>
      {tab === 'hud' && <HudScreen />}
      {tab === 'run' && <RunScreen />}
      {tab === 'weight' && <WeightScreen />}
      {tab === 'history' && <HistoryScreen />}
      {tab === 'settings' && <SettingsScreen boot={boot} />}
    </AppShell>
  );
}
