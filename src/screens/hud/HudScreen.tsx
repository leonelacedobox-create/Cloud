import { OperatorCard } from '@/components/avatar/OperatorCard';
import { HudShortcuts } from '@/components/hud/HudShortcuts';
import { WeightChart } from '@/components/charts/WeightChart';
import { CravingButton } from '@/components/craving/CravingButton';
import { ChallengesCard } from '@/components/discipline/ChallengesCard';
import { ChecklistCard } from '@/components/discipline/ChecklistCard';
import { DebtCard } from '@/components/discipline/DebtCard';
import { HeatmapCard } from '@/components/discipline/HeatmapCard';
import { HydrationCard } from '@/components/discipline/HydrationCard';
import { StreakCard } from '@/components/discipline/StreakCard';
import { CalorieBudgetBar } from '@/components/food/CalorieBudgetBar';
import { Screen } from '@/components/layout/Screen';
import { DeviationCard } from '@/components/mission/DeviationCard';
import { PredictorCard } from '@/components/mission/PredictorCard';
import { ScenarioCard } from '@/components/mission/ScenarioCard';
import { MessageBanner } from '@/components/mission/MessageBanner';
import { MetabolismPanel } from '@/components/mission/MetabolismPanel';
import { MissionStatusCard } from '@/components/mission/MissionStatusCard';
import { InstallCard } from '@/components/pwa/InstallCard';
import { TrendIndicator } from '@/components/mission/TrendIndicator';
import { WeightProgressBar } from '@/components/mission/WeightProgressBar';
import { missionStartDay } from '@/state/ledger';
import { useMission } from '@/state/mission';
import { StrengthCard } from '@/components/strength/StrengthCard';

/**
 * HUD principal. Orden por urgencia: mensaje → tiempo → progreso → hoy.
 * El detalle (plan, metabolismo) vive en la pestaña Peso.
 */
export function HudScreen() {
  const m = useMission();
  if (!m) return null;

  return (
    <Screen title="HUD" aside={<CravingButton />}>
      <MessageBanner msg={m.message} />
      <HudShortcuts />
      <MissionStatusCard m={m} />
      <InstallCard />
      <WeightProgressBar start={m.profile.startWeight} current={m.currentKg} target={m.profile.targetWeight} />
      <DeviationCard m={m} />
      {!m.accomplished && <PredictorCard m={m} />}
      {!m.accomplished && <ScenarioCard m={m} />}
      {m.profile.bio ? <CalorieBudgetBar m={m} /> : <MetabolismPanel m={m} />}
      <HydrationCard fallbackKg={m.currentKg} />
      <StrengthCard kg={m.currentKg} />
      <ChecklistCard />
      <StreakCard />
      <ChallengesCard />
      <HeatmapCard />
      <DebtCard />
      <TrendIndicator points={m.weights} />
      <WeightChart plan={m.profile} weights={m.weights} />
      <OperatorCard
        currentKg={m.currentKg}
        remainingKg={Math.max(0, m.currentKg - m.profile.targetWeight)}
        startKg={m.profile.startWeight}
        targetKg={m.profile.targetWeight}
        since={missionStartDay(m.profile)}
        deadline={m.profile.deadline}
      />
    </Screen>
  );
}
