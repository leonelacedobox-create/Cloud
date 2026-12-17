import { Screen } from '@/components/layout/Screen';
import { PlanPanel } from '@/components/mission/PlanPanel';
import { ControlPhotos } from '@/components/weight/ControlPhotos';
import { WeightLog } from '@/components/weight/WeightLog';
import { useMission } from '@/state/mission';

export function WeightScreen() {
  const m = useMission();
  if (!m) return null;
  return (
    <Screen title="Peso / Meta">
      <WeightLog entries={m.weights} />
      <ControlPhotos entries={m.weights} startKg={m.profile.startWeight} />
      <PlanPanel plan={m.plan} currentKg={m.currentKg} targetKg={m.profile.targetWeight} />
    </Screen>
  );
}
