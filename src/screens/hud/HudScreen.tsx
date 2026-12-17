import { ReservedSlot } from '@/components/hud/ReservedSlot';
import { Screen } from '@/components/layout/Screen';
import { MessageBanner } from '@/components/mission/MessageBanner';
import { MissionStatusCard } from '@/components/mission/MissionStatusCard';
import { PlanPanel } from '@/components/mission/PlanPanel';
import { TrendIndicator } from '@/components/mission/TrendIndicator';
import { WeightProgressBar } from '@/components/mission/WeightProgressBar';
import { useMission } from '@/state/mission';

/** HUD principal. */
export function HudScreen() {
  const m = useMission();
  if (!m) return null;

  return (
    <Screen title="HUD">
      <MessageBanner msg={m.message} />
      <MissionStatusCard m={m} />
      <WeightProgressBar start={m.profile.startWeight} current={m.currentKg} target={m.profile.targetWeight} />
      <TrendIndicator points={m.weights} />
      <PlanPanel plan={m.plan} currentKg={m.currentKg} targetKg={m.profile.targetWeight} />
      <div className="grid grid-cols-[96px_1fr] gap-4">
        <ReservedSlot label="Avatar" className="aspect-square" />
        <ReservedSlot label="Progreso" />
      </div>
    </Screen>
  );
}
