import { ReservedSlot } from '@/components/hud/ReservedSlot';
import { Screen } from '@/components/layout/Screen';
import { MissionStatusCard } from '@/components/mission/MissionStatusCard';
import { PlanPanel } from '@/components/mission/PlanPanel';
import { useMission } from '@/state/mission';

/** HUD principal. */
export function HudScreen() {
  const m = useMission();
  if (!m) return null;

  return (
    <Screen title="HUD">
      <MissionStatusCard m={m} />
      <PlanPanel plan={m.plan} currentKg={m.currentKg} targetKg={m.profile.targetWeight} />
      <div className="grid grid-cols-[96px_1fr] gap-4">
        <ReservedSlot label="Avatar" className="aspect-square" />
        <ReservedSlot label="Progreso" />
      </div>
    </Screen>
  );
}
