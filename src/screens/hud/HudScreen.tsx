import { OperatorCard } from '@/components/avatar/OperatorCard';
import { ChecklistCard } from '@/components/discipline/ChecklistCard';
import { DebtCard } from '@/components/discipline/DebtCard';
import { StreakCard } from '@/components/discipline/StreakCard';
import { CalorieBudgetBar } from '@/components/food/CalorieBudgetBar';
import { ReservedSlot } from '@/components/hud/ReservedSlot';
import { Screen } from '@/components/layout/Screen';
import { MessageBanner } from '@/components/mission/MessageBanner';
import { MetabolismPanel } from '@/components/mission/MetabolismPanel';
import { MissionStatusCard } from '@/components/mission/MissionStatusCard';
import { TrendIndicator } from '@/components/mission/TrendIndicator';
import { WeightProgressBar } from '@/components/mission/WeightProgressBar';
import { useMission } from '@/state/mission';

/**
 * HUD principal. Orden por urgencia: mensaje → tiempo → progreso → hoy.
 * El detalle (plan, metabolismo) vive en la pestaña Peso.
 */
export function HudScreen() {
  const m = useMission();
  if (!m) return null;

  return (
    <Screen title="HUD">
      <MessageBanner msg={m.message} />
      <MissionStatusCard m={m} />
      <WeightProgressBar start={m.profile.startWeight} current={m.currentKg} target={m.profile.targetWeight} />
      {m.profile.bio ? <CalorieBudgetBar m={m} /> : <MetabolismPanel m={m} />}
      <ChecklistCard />
      <StreakCard />
      <DebtCard />
      <TrendIndicator points={m.weights} />
      <OperatorCard currentKg={m.currentKg} remainingKg={Math.max(0, m.currentKg - m.profile.targetWeight)} />
      <ReservedSlot label="Gráfico de progreso" className="h-32" />
    </Screen>
  );
}
