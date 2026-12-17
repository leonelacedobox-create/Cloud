import { useCallback, useState } from 'react';
import { RunDetail } from '@/components/history/RunDetail';
import { RunList } from '@/components/history/RunList';
import { Screen } from '@/components/layout/Screen';
import { RecordsCard } from '@/components/records/RecordsCard';
import { PaceChart } from '@/components/charts/PaceChart';
import { PaceWeightChart } from '@/components/charts/PaceWeightChart';
import { WeeklyVolumeChart } from '@/components/charts/WeeklyVolumeChart';
import { BalanceChart } from '@/components/charts/BalanceChart';
import { dayKey } from '@/core/time/dates';
import { profileStore } from '@/state/profile';
import { useBackClose } from '@/core/device/useBackClose';
import { useStore } from '@/core/storage/persisted';
import { runsStore } from '@/state/runs';

export function HistoryScreen() {
  const runs = useStore(runsStore);
  const profile = useStore(profileStore);
  const [openId, setOpenId] = useState<string | null>(null);
  const close = useCallback(() => setOpenId(null), []);
  const open = openId ? runs.find((r) => r.id === openId) ?? null : null;
  useBackClose(!!open, close);

  if (open) return <RunDetail run={open} onClose={close} />;
  return (
    <Screen title="Historial">
      <RecordsCard onOpen={setOpenId} />
      {profile && <WeeklyVolumeChart runs={runs} since={dayKey(new Date(profile.startDate))} />}
      <PaceChart runs={runs} onOpen={setOpenId} />
      <BalanceChart />
      {profile && <PaceWeightChart runs={runs} targetKg={profile.targetWeight} onOpen={setOpenId} />}
      <RunList runs={runs} onOpen={setOpenId} />
    </Screen>
  );
}
