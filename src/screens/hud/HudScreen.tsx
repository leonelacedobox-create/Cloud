import { OperatorCard } from '@/components/avatar/OperatorCard';
import { ReservedSlot } from '@/components/hud/ReservedSlot';
import { Screen } from '@/components/layout/Screen';
import { CalorieBudgetBar } from '@/components/food/CalorieBudgetBar';
import { MetabolismPanel } from '@/components/mission/MetabolismPanel';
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
      <CalorieBudgetBar m={m} />
      <MetabolismPanel m={m} />
      <PlanPanel plan={m.plan} currentKg={m.currentKg} targetKg={m.profile.targetWeight} />
      <OperatorCard currentKg={m.currentKg} remainingKg={Math.max(0, m.currentKg - m.profile.targetWeight)} />
      <ReservedSlot label="Gráfico de progreso" className="h-32" />
    </Screen>
  );
}
