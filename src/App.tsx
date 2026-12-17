import { StatusBar } from '@/components/hud/StatusBar';
import { AppShell } from '@/components/layout/AppShell';
import { BottomNav } from '@/components/nav/BottomNav';
import type { BootRecord } from '@/core/storage/bootRecord';
import { useStore } from '@/core/storage/persisted';
import { IconPlus } from '@/components/icons/Icons';
import { Fab } from '@/components/ui/Fab';
import { WeightEntrySheet } from '@/components/weight/WeightEntrySheet';
import { useState } from 'react';
import { currentWeight } from '@/state/mission';
import { weightsStore } from '@/state/weights';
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
  const weights = useStore(weightsStore);
  const [weighOpen, setWeighOpen] = useState(false);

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
      {(tab === 'hud' || tab === 'weight') && (
        <Fab label="Registrar peso" onClick={() => setWeighOpen(true)}>
          <IconPlus width={28} height={28} />
        </Fab>
      )}
      <WeightEntrySheet open={weighOpen} onClose={() => setWeighOpen(false)} lastKg={currentWeight(profile, weights)} />
    </AppShell>
  );
}
