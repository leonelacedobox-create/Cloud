import { lazy, Suspense, useCallback, useEffect, useState } from 'react';
import { RunDetail } from '@/components/history/RunDetail';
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
import { setHistoryView, uiStore, type HistoryView } from '@/state/ui';
import { RUN_TAGS, type RunTag } from '@/core/run/tags';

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
  const { historyView } = useStore(uiStore);
  const [openId, setOpenId] = useState<string | null>(null);
  const [tag, setTag] = useState<RunTag | null>(null);
  const used = RUN_TAGS.filter((t) => runs.some((r) => r.tags?.includes(t.id)));
  const shown = tag ? runs.filter((r) => r.tags?.includes(tag)) : runs;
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
          {used.length > 0 && (
            <div className="flex flex-wrap gap-1.5" role="group" aria-label="Filtrar carreras por etiqueta">
              {used.map((t) => (
                <button
                  key={t.id}
                  type="button"
                  aria-pressed={tag === t.id}
                  onClick={() => setTag(tag === t.id ? null : t.id)}
                  className={`min-h-9 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${tag === t.id ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
                >
                  {t.label}
                </button>
              ))}
            </div>
          )}
          <RunList runs={shown} onOpen={setOpenId} />
        </>
      )}
    </Screen>
  );
}
