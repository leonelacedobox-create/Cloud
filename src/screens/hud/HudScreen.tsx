import { PrimaryTiles } from '@/components/hud/PrimaryTiles';
import { MissionBanner } from '@/components/hud/MissionBanner';
import type { ReactNode } from 'react';
import { OperatorCard } from '@/components/avatar/OperatorCard';
import { HudShortcuts } from '@/components/hud/HudShortcuts';
import { WeightChart } from '@/components/charts/WeightChart';
import { CravingButton } from '@/components/craving/CravingButton';
import { ChallengesCard } from '@/components/discipline/ChallengesCard';
import { GoalDistanceCard } from '@/components/mission/GoalDistanceCard';
import { FieldReportCard } from '@/components/mission/FieldReportCard';
import { PatchesCard } from '@/components/mission/PatchesCard';
import { ChecklistCard } from '@/components/discipline/ChecklistCard';
import { DisciplineIndexCard } from '@/components/discipline/DisciplineIndexCard';
import { DebtCard } from '@/components/discipline/DebtCard';
import { HeatmapCard } from '@/components/discipline/HeatmapCard';
import { HydrationCard } from '@/components/discipline/HydrationCard';
import { SleepCard } from '@/components/body/SleepCard';
import { SleepPerfCard } from '@/components/body/SleepPerfCard';
import { CaffeineCard } from '@/components/body/CaffeineCard';
import { PainCard } from '@/components/body/PainCard';
import { StreakCard } from '@/components/discipline/StreakCard';
import { CalorieBudgetBar } from '@/components/food/CalorieBudgetBar';
import { Screen } from '@/components/layout/Screen';
import { DeviationCard } from '@/components/mission/DeviationCard';
import { PredictorCard } from '@/components/mission/PredictorCard';
import { ScenarioCard } from '@/components/mission/ScenarioCard';
import { WeighCountdownCard } from '@/components/mission/WeighCountdownCard';
import { WeekCompareCard } from '@/components/mission/WeekCompareCard';
import { WeekendShieldBanner } from '@/components/discipline/WeekendShieldBanner';
import { WhtrCard } from '@/components/body/WhtrCard';
import { ExcusePrompt } from '@/components/discipline/ExcusePrompt';
import { InactiveBanner } from '@/components/discipline/InactiveBanner';
import { useInactivity } from '@/state/inactivity';
import { ProjectionCard } from '@/components/mission/ProjectionCard';
import { MissionLights } from '@/components/mission/MissionLights';
import { NoMercyHud } from '@/components/mission/NoMercyHud';
import { StatusCard } from '@/components/mission/StatusCard';
import { CleanDaysCard } from '@/components/discipline/CleanDaysCard';
import { RedZoneBanner } from '@/components/mission/RedZoneBanner';
import { MessageBanner } from '@/components/mission/MessageBanner';
import { MetabolismPanel } from '@/components/mission/MetabolismPanel';
import { MissionStatusCard } from '@/components/mission/MissionStatusCard';
import { InstallCard } from '@/components/pwa/InstallCard';
import { TrendIndicator } from '@/components/mission/TrendIndicator';
import { WeightProgressBar } from '@/components/mission/WeightProgressBar';
import { missionStartDay } from '@/state/ledger';
import { useMission } from '@/state/mission';
import { settingsStore } from '@/state/settings';
import { useStore } from '@/core/storage/persisted';
import { visibleModules, type HudModuleId } from '@/core/hud/layout';
import { StrengthCard } from '@/components/strength/StrengthCard';
import { TrainingCard } from '@/components/training/TrainingCard';
import { Reto100Card } from '@/components/strength/Reto100Card';
import { LoadCard } from '@/components/training/LoadCard';
import { FitnessIndexCard } from '@/components/training/FitnessIndexCard';
import { PlanCard } from '@/components/training/PlanCard';
import { IntensityCard } from '@/components/training/IntensityCard';
import { StepsCard } from '@/components/body/StepsCard';
import { MonthKmCard } from '@/components/run/MonthKmCard';

/**
 * HUD principal. Núcleo fijo por urgencia: mensaje → accesos → tiempo → progreso.
 * Debajo, los módulos en el orden que eligió el operador (Ajustes → Módulos del HUD).
 */
export function HudScreen() {
  const m = useMission();
  const { hudLayout, noMercy } = useStore(settingsStore);
  const idle = useInactivity();
  if (!m) return null;

  const modules: Record<HudModuleId, () => ReactNode> = {
    deviation: () => <DeviationCard m={m} />,
    weighin: () => <WeighCountdownCard />,
    plan: () => <PlanCard />,
    intensity: () => <IntensityCard />,
    predictor: () => !m.accomplished && <PredictorCard m={m} />,
    distance: () => <GoalDistanceCard m={m} />,
    projection: () => !m.accomplished && <ProjectionCard m={m} />,
    scenario: () => !m.accomplished && <ScenarioCard m={m} />,
    budget: () => (m.profile.bio ? <CalorieBudgetBar m={m} /> : <MetabolismPanel m={m} />),
    hydration: () => <HydrationCard fallbackKg={m.currentKg} />,
    sleep: () => <SleepCard />,
    sleepperf: () => <SleepPerfCard />,
    caffeine: () => <CaffeineCard />,
    steps: () => <StepsCard kg={m.currentKg} />,
    strength: () => <StrengthCard kg={m.currentKg} />,
    training: () => <TrainingCard kg={m.currentKg} />,
    reto100: () => <Reto100Card kg={m.currentKg} />,
    load: () => <LoadCard />,
    pain: () => <PainCard />,
    fitness: () => <FitnessIndexCard />,
    checklist: () => <ChecklistCard />,
    streak: () => <StreakCard />,
    dindex: () => <DisciplineIndexCard />,
    clean: () => <CleanDaysCard />,
    challenges: () => <ChallengesCard />,
    patches: () => <PatchesCard />,
    report: () => <FieldReportCard />,
    monthkm: () => <MonthKmCard />,
    heatmap: () => <HeatmapCard />,
    debt: () => <DebtCard />,
    trend: () => <TrendIndicator points={m.weights} />,
    weekcmp: () => <WeekCompareCard m={m} />,
    whtr: () => <WhtrCard />,
    chart: () => <WeightChart plan={m.profile} weights={m.weights} />,
    operator: () => (
      <OperatorCard
        currentKg={m.currentKg}
        remainingKg={Math.max(0, m.currentKg - m.profile.targetWeight)}
        startKg={m.profile.startWeight}
        targetKg={m.profile.targetWeight}
        since={missionStartDay(m.profile)}
        deadline={m.profile.deadline}
      />
    ),
  };

  if (noMercy) {
    return (
      <Screen title="HUD" aside={<CravingButton />}>
        <NoMercyHud m={m} />
        <ExcusePrompt />
        <MissionLights fallbackKg={m.currentKg} />
      </Screen>
    );
  }

  return (
    <Screen title="HUD" aside={<CravingButton />}>
      <MissionBanner m={m} />
      <MessageBanner msg={m.message} />
      <PrimaryTiles m={m} />
      <InactiveBanner i={idle} />
      <ExcusePrompt />
      <RedZoneBanner m={m} />
      <WeekendShieldBanner />
      <HudShortcuts />
      <MissionLights fallbackKg={m.currentKg} />
      <StatusCard m={m} />
      <div id="hud-mission" className="scroll-mt-16">
        <MissionStatusCard m={m} />
      </div>
      <InstallCard />
      <WeightProgressBar start={m.profile.startWeight} current={m.currentKg} target={m.profile.targetWeight} />
      {visibleModules(hudLayout).map((id) => (
        // ancla para el tablero; vacío (módulo sin datos) no ocupa lugar ni suma separación
        <div key={id} id={`hud-mod-${id}`} className="scroll-mt-16 empty:hidden">
          {modules[id]()}
        </div>
      ))}
    </Screen>
  );
}
