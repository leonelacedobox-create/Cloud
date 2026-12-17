import { Suspense, useEffect } from 'react';
import { StatusBar } from '@/components/hud/StatusBar';
import { markReady } from '@/core/device/perf';
import { IconPlus } from '@/components/icons/Icons';
import { AppShell } from '@/components/layout/AppShell';
import { BottomNav } from '@/components/nav/BottomNav';
import { Fab } from '@/components/ui/Fab';
import { WeightEntrySheet } from '@/components/weight/WeightEntrySheet';
import type { BootRecord } from '@/core/storage/bootRecord';
import { useStore } from '@/core/storage/persisted';
import { HudScreen } from '@/screens/hud/HudScreen';
import { HistoryScreen, OnboardingScreen, preloadScreens, ScreenFallback, SettingsScreen, WeightScreen } from '@/screens/lazy';
import { RunScreen } from '@/screens/run/RunScreen';
import { currentWeight } from '@/state/mission';
import { profileStore } from '@/state/profile';
import { closeWeigh, openWeigh, weighSheetStore } from '@/state/sheets';
import { setTab, uiStore } from '@/state/ui';
import { useReadable } from '@/core/store/store';
import { weightsStore } from '@/state/weights';
import { daysStore } from '@/state/days';
import { runsStore } from '@/state/runs';
import { strengthStore } from '@/state/strength';
import { workoutsStore } from '@/state/workouts';
import { ensureWeekPlan } from '@/state/plan';
import { syncLedger } from '@/state/ledger';
import { bootAudit } from '@/state/audit';
import { armShield, settingsStore } from '@/state/settings';
import { useEventWatcher } from '@/state/events';
import { useWeighAlert } from '@/state/weighIn';
import { useInactiveMark, useInactivity } from '@/state/inactivity';
import { usePatchWatcher } from '@/state/patches';
import { useTapSound } from '@/components/feedback/useTapSound';
import { CravingOverlay } from '@/components/craving/CravingOverlay';
import { FocusHost } from '@/components/focus/FocusHost';
import { Toaster } from '@/components/notify/Toaster';
import { RoutineHost } from '@/components/training/RoutineHost';
import { RedZoneStrip } from '@/components/mission/RedZoneStrip';
import { SimStrip } from '@/components/sim/SimStrip';
import { useNow } from '@/core/time/useNow';
import { useToday } from '@/core/time/useToday';

export function App({ boot }: { boot: BootRecord | null }) {
  useEffect(markReady, []);
  const { tab } = useStore(uiStore);
  const profile = useStore(profileStore);
  const weights = useStore(weightsStore);
  const weighOpen = useReadable(weighSheetStore);
  const days = useStore(daysStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const workouts = useStore(workoutsStore);
  useNow(60_000); // repinta cada minuto lo que depende de la hora
  const today = useToday(); // cambia justo a la medianoche
  // Cierre de días: al abrir, al cambiar de día y cuando cambian los registros.
  const settings = useStore(settingsStore);
  useEffect(() => {
    if (profile) armShield(today);
  }, [profile, today, settings.weekendShield, settings.autoAdjust]);
  // plan de la semana: se arma solo al empezar cada semana (lunes) o en la primera apertura
  const hasProfile = !!profile;
  useEffect(() => {
    if (hasProfile) ensureWeekPlan(today);
  }, [hasProfile, today]);
  useEffect(() => {
    const t = setTimeout(() => bootAudit(), 2500);
    return () => clearTimeout(t);
  }, [today]);
  useEffect(() => {
    const t = setTimeout(() => syncLedger(today), 300);
    return () => clearTimeout(t);
  }, [today, profile, weights, days, runs, strength, workouts, settings.weekendShield, settings.shieldFrom, settings.autoAdjust, settings.adjustFrom]);

  useEventWatcher();
  useWeighAlert();
  usePatchWatcher(today);
  useInactiveMark(useInactivity());
  useTapSound();
  const onboarded = !!profile;
  useEffect(() => {
    if (onboarded) preloadScreens();
  }, [onboarded]);

  if (!profile) {
    return (
      <AppShell top={<><StatusBar /><SimStrip onboarding /></>}>
        <Suspense fallback={<ScreenFallback />}>
          <OnboardingScreen />
        </Suspense>
        <Toaster />
      </AppShell>
    );
  }

  return (
    <AppShell top={<><StatusBar bell /><SimStrip /><RedZoneStrip /></>} bottom={<BottomNav active={tab} onChange={setTab} />} scrollKey={tab}>
      {tab === 'hud' && <HudScreen />}
      {tab === 'run' && <RunScreen />}
      <Suspense fallback={<ScreenFallback />}>
        {tab === 'weight' && <WeightScreen />}
        {tab === 'history' && <HistoryScreen />}
        {tab === 'settings' && <SettingsScreen boot={boot} />}
      </Suspense>
      {(tab === 'hud' || tab === 'weight') && (
        <Fab label="Registrar peso" onClick={openWeigh}>
          <IconPlus width={28} height={28} />
        </Fab>
      )}
      <WeightEntrySheet open={weighOpen} onClose={closeWeigh} lastKg={currentWeight(profile, weights)} />
      <RoutineHost />
      <FocusHost />
      <CravingOverlay />
      <Toaster />
    </AppShell>
  );
}
