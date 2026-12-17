import { BalanceChart } from '@/components/charts/BalanceChart';
import { PaceChart } from '@/components/charts/PaceChart';
import { PaceWeightChart } from '@/components/charts/PaceWeightChart';
import { WeeklyVolumeChart } from '@/components/charts/WeeklyVolumeChart';
import { YearKmChart } from '@/components/charts/YearKmChart';
import { ExcuseLogCard } from '@/components/discipline/ExcuseLogCard';
import { TagPaceCard } from '@/components/history/TagPaceCard';
import type { RunRecord } from '@/core/run/record';
import { dayKey } from '@/core/time/dates';
import type { Profile } from '@/state/profile';

/** Análisis: volumen, balance, ritmo y ritmo vs. peso. Se carga aparte (chunk propio). */
export default function AnalysisView({ runs, profile, onOpen }: { runs: readonly RunRecord[]; profile: Profile; onOpen: (id: string) => void }) {
  return (
    <>
      <WeeklyVolumeChart runs={runs} since={dayKey(new Date(profile.startDate))} />
      <YearKmChart runs={runs} />
      <BalanceChart />
      <PaceChart runs={runs} onOpen={onOpen} />
      <PaceWeightChart runs={runs} targetKg={profile.targetWeight} onOpen={onOpen} />
      <TagPaceCard runs={runs} />
      <ExcuseLogCard />
    </>
  );
}
