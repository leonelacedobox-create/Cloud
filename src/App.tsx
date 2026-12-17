import { StatusBar } from '@/components/hud/StatusBar';
import { AppShell } from '@/components/layout/AppShell';
import { BottomNav } from '@/components/nav/BottomNav';
import type { BootRecord } from '@/core/storage/bootRecord';
import { useStore } from '@/core/storage/persisted';
import { HistoryScreen } from '@/screens/history/HistoryScreen';
import { HudScreen } from '@/screens/hud/HudScreen';
import { RunScreen } from '@/screens/run/RunScreen';
import { SettingsScreen } from '@/screens/settings/SettingsScreen';
import { WeightScreen } from '@/screens/weight/WeightScreen';
import { OnboardingScreen } from '@/screens/onboarding/OnboardingScreen';
import { profileStore } from '@/state/profile';
import { setTab, uiStore } from '@/state/ui';

export function App({ boot }: { boot: BootRecord | null }) {
  const { tab } = useStore(uiStore);
  const profile = useStore(profileStore);

  if (!profile) {
    return (
      <AppShell top={<StatusBar />}>
        <OnboardingScreen />
      </AppShell>
    );
  }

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
