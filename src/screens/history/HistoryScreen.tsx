import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react';
import { RunDetail } from '@/components/history/RunDetail';
import { RunFilters } from '@/components/history/RunFilters';
import { RunList } from '@/components/history/RunList';
import { MonthCalendar } from '@/components/history/MonthCalendar';
import { Screen } from '@/components/layout/Screen';
import { RecordsCard } from '@/components/records/RecordsCard';
import { SuspectRunsCard } from '@/components/history/SuspectRunsCard';
import { Segmented } from '@/components/ui/Segmented';
import { useBackClose } from '@/core/device/useBackClose';
import { useStore } from '@/core/storage/persisted';
import { profileStore } from '@/state/profile';
import { runsStore } from '@/state/runs';
import { clearRunFilter, setHistoryView, uiStore, type HistoryView } from '@/state/ui';
import { applyFilter } from '@/core/history/filter';
import { dayKey } from '@/core/time/dates';

const loadAnalysis = () => import('./AnalysisView');
const AnalysisView = lazy(loadAnalysis);

const VIEWS = [
  { value: 'runs', label: 'Carreras' },
  { value: 'calendar', label: 'Calendario' },
  { value: 'analysis', label: 'Análisis' },
] as const satisfies readonly { value: HistoryView; label: string }[];

export function HistoryScreen() {
  const runs = useStore(runsStore);
  const profile = useStore(profileStore);
  const { historyView, runFilter } = useStore(uiStore);
  const [openId, setOpenId] = useState<string | null>(null);
  const today = dayKey();
  const shown = useMemo(() => applyFilter(runs, runFilter, today), [runs, runFilter, today]);
  const close = useCallback(() => setOpenId(null), []);
  const open = openId ? runs.find((r) => r.id === openId) ?? null : null;
  useBackClose(!!open, close);
  // el análisis (gráficos) se baja en reposo apenas se entra al historial
  useEffect(() => {
    const id = setTimeout(() => void loadAnalysis().catch(() => undefined), 600);
    return () => clearTimeout(id);
  }, []);

  if (open) return <RunDetail run={open} onClose={close} />;
  return (
    <Screen title="Historial">
      <Segmented full label="Vista del historial" value={historyView} options={VIEWS} onChange={setHistoryView} />
      {historyView === 'calendar' && profile ? (
        <MonthCalendar onOpen={setOpenId} />
      ) : historyView === 'analysis' && profile ? (
        <Suspense fallback={<p className="py-10 text-center text-[0.625rem] uppercase tracking-[0.3em] text-dim">Cargando análisis…</p>}>
          <AnalysisView runs={runs} profile={profile} onOpen={setOpenId} />
        </Suspense>
      ) : (
        <>
          <SuspectRunsCard runs={runs} />
          <RecordsCard onOpen={setOpenId} />
          {runs.length > 0 && <RunFilters runs={runs} />}
          <RunList key={JSON.stringify(runFilter)} runs={shown} total={runs.length} onOpen={setOpenId} onClear={clearRunFilter} />
        </>
      )}
    </Screen>
  );
}
