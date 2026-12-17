import { useEffect } from 'react';
import { StatusBar } from '@/components/hud/StatusBar';
import { IconPlus } from '@/components/icons/Icons';
import { AppShell } from '@/components/layout/AppShell';
import { BottomNav } from '@/components/nav/BottomNav';
import { Fab } from '@/components/ui/Fab';
import { WeightEntrySheet } from '@/components/weight/WeightEntrySheet';
import type { BootRecord } from '@/core/storage/bootRecord';
import { useStore } from '@/core/storage/persisted';
import { HistoryScreen } from '@/screens/history/HistoryScreen';
import { HudScreen } from '@/screens/hud/HudScreen';
import { OnboardingScreen } from '@/screens/onboarding/OnboardingScreen';
import { RunScreen } from '@/screens/run/RunScreen';
import { SettingsScreen } from '@/screens/settings/SettingsScreen';
import { WeightScreen } from '@/screens/weight/WeightScreen';
import { currentWeight } from '@/state/mission';
import { profileStore } from '@/state/profile';
import { closeWeigh, openWeigh, weighSheetStore } from '@/state/sheets';
import { setTab, uiStore } from '@/state/ui';
import { useReadable } from '@/core/store/store';
import { weightsStore } from '@/state/weights';
import { daysStore } from '@/state/days';
import { runsStore } from '@/state/runs';
import { strengthStore } from '@/state/strength';
import { syncLedger } from '@/state/ledger';
import { useEventWatcher } from '@/state/events';
import { useTapSound } from '@/components/feedback/useTapSound';
import { CravingOverlay } from '@/components/craving/CravingOverlay';
import { Toaster } from '@/components/notify/Toaster';
import { dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';

export function App({ boot }: { boot: BootRecord | null }) {
  const { tab } = useStore(uiStore);
  const profile = useStore(profileStore);
  const weights = useStore(weightsStore);
  const weighOpen = useReadable(weighSheetStore);
  const days = useStore(daysStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const today = dayKey(useNow(60_000));
  // Cierre de días: al abrir, al cambiar de día y cuando cambian los registros.
  useEffect(() => {
    const t = setTimeout(() => syncLedger(today), 300);
    return () => clearTimeout(t);
  }, [today, profile, weights, days, runs, strength]);

  useEventWatcher();
  useTapSound();

  if (!profile) {
    return (
      <AppShell top={<StatusBar />}>
        <OnboardingScreen />
        <Toaster />
      </AppShell>
    );
  }

  return (
    <AppShell top={<StatusBar bell />} bottom={<BottomNav active={tab} onChange={setTab} />} scrollKey={tab}>
      {tab === 'hud' && <HudScreen />}
      {tab === 'run' && <RunScreen />}
      {tab === 'weight' && <WeightScreen />}
      {tab === 'history' && <HistoryScreen />}
      {tab === 'settings' && <SettingsScreen boot={boot} />}
      {(tab === 'hud' || tab === 'weight') && (
        <Fab label="Registrar peso" onClick={openWeigh}>
          <IconPlus width={28} height={28} />
        </Fab>
      )}
      <WeightEntrySheet open={weighOpen} onClose={closeWeigh} lastKg={currentWeight(profile, weights)} />
      <CravingOverlay />
      <Toaster />
    </AppShell>
  );
}
