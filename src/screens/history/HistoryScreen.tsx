import { lazy, Suspense, useCallback, useEffect, useState } from 'react';
import { RunDetail } from '@/components/history/RunDetail';
import { RunList } from '@/components/history/RunList';
import { Screen } from '@/components/layout/Screen';
import { RecordsCard } from '@/components/records/RecordsCard';
import { Segmented } from '@/components/ui/Segmented';
import { useBackClose } from '@/core/device/useBackClose';
import { useStore } from '@/core/storage/persisted';
import { profileStore } from '@/state/profile';
import { runsStore } from '@/state/runs';
import { setHistoryView, uiStore, type HistoryView } from '@/state/ui';

const loadAnalysis = () => import('./AnalysisView');
const AnalysisView = lazy(loadAnalysis);

const VIEWS = [
  { value: 'runs', label: 'Carreras' },
  { value: 'analysis', label: 'Análisis' },
] as const satisfies readonly { value: HistoryView; label: string }[];

export function HistoryScreen() {
  const runs = useStore(runsStore);
  const profile = useStore(profileStore);
  const { historyView } = useStore(uiStore);
  const [openId, setOpenId] = useState<string | null>(null);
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
      {historyView === 'analysis' && profile ? (
        <Suspense fallback={<p className="py-10 text-center text-[0.625rem] uppercase tracking-[0.3em] text-dim">Cargando análisis…</p>}>
          <AnalysisView runs={runs} profile={profile} onOpen={setOpenId} />
        </Suspense>
      ) : (
        <>
          <RecordsCard onOpen={setOpenId} />
          <RunList runs={runs} onOpen={setOpenId} />
        </>
      )}
    </Screen>
  );
}
