import { Screen } from '@/components/layout/Screen';
import { MetabolismPanel } from '@/components/mission/MetabolismPanel';
import { PlanPanel } from '@/components/mission/PlanPanel';
import { ControlPhotos } from '@/components/weight/ControlPhotos';
import { ProgressGallery } from '@/components/weight/ProgressGallery';
import { BeforeAfterCard } from '@/components/weight/BeforeAfterCard';
import { WeightLog } from '@/components/weight/WeightLog';
import { MeasuresCard } from '@/components/body/MeasuresCard';
import { WhtrCard } from '@/components/body/WhtrCard';
import { MilestonesCard } from '@/components/mission/MilestonesCard';
import { useMission } from '@/state/mission';

export function WeightScreen() {
  const m = useMission();
  if (!m) return null;
  return (
    <Screen title="Peso / Meta">
      <PlanPanel plan={m.plan} currentKg={m.currentKg} targetKg={m.profile.targetWeight} />
      <MilestonesCard m={m} />
      <MetabolismPanel m={m} />
      <MeasuresCard />
      <WhtrCard />
      <WeightLog entries={m.weights} />
      <ControlPhotos entries={m.weights} startKg={m.profile.startWeight} />
      <ProgressGallery entries={m.weights} startKg={m.profile.startWeight} />
      <BeforeAfterCard entries={m.weights} startKg={m.profile.startWeight} />
    </Screen>
  );
}
