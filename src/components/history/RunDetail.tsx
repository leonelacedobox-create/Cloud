import { useMemo, useState } from 'react';
import { LazyShareSheet as ShareSheet } from '@/components/share/LazyShareSheet';
import { APP_VERSION } from '@/config/app';
import type { CardSpec } from '@/core/share/cards';
import { fmtDay } from '@/core/time/dates';
import { LazyRunMap } from '@/components/map/LazyRunMap';
import { RunSummaryCard } from '@/components/run/RunSummaryCard';
import { SplitsTable } from '@/components/run/SplitsTable';
import { LapsTable } from '@/components/run/LapsTable';
import { RunDebrief } from '@/components/run/RunDebrief';
import { RunTagsPicker } from '@/components/run/RunTagsPicker';
import { KmPaceChart } from '@/components/charts/KmPaceChart';
import { KcalMinuteChart } from '@/components/charts/KcalMinuteChart';
import { Button } from '@/components/ui/Button';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { KV } from '@/components/ui/KV';
import { HudFrame } from '@/components/hud/HudFrame';
import { decodeRoute, recordSplits, recordSummary, type RunRecord } from '@/core/run/record';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { fmtGoal } from '@/core/run/goal';
import { PR_LABEL } from '@/components/records/prText';
import { heldBy, runRecords } from '@/core/records/records';
import { useStore } from '@/core/storage/persisted';
import { mottoOf, phrasesStore } from '@/state/phrases';
import { deleteRun, runsStore } from '@/state/runs';
import { dec } from '@/core/format/number';
import { EvacuationRunNote } from '@/modules/evacuation/EvacuationSummary';

/** Carrera pasada: mapa negro con el recorrido, informe y parciales. */
export function RunDetail({ run, onClose }: { run: RunRecord; onClose: () => void }) {
  const points = useMemo(() => {
    try {
      return decodeRoute(run.route);
    } catch {
      return [];
    }
  }, [run.route]);
  const splits = recordSplits(run);
  const runs = useStore(runsStore);
  const held = heldBy(runRecords(runs), run.id);
  const [sharing, setSharing] = useState(false);
  const spec = (): CardSpec => ({
    kind: 'run',
    data: {
      date: fmtDay(run.date),
      km: run.distanceM / 1000,
      duration: fmtDuration(run.durationMs),
      pace: fmtPace(run.avgPaceS),
      kcal: Math.round(run.kcal),
      route: points,
      records: held.map((k) => PR_LABEL[k]),
      motto: mottoOf(phrasesStore.get()),
      version: APP_VERSION,
    },
  });

  return (
    <div className="flex flex-col gap-4 p-4 pb-24">
      <Button tone="ghost" onClick={onClose} className="w-auto self-start px-4">
        ← Volver
      </Button>
      {held.length > 0 && (
        <p className="border border-ok px-3 py-2 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ok">
          ★ Récord vigente: {held.map((k) => PR_LABEL[k]).join(' · ')}
        </p>
      )}
      <EvacuationRunNote runId={run.id} />
      <RunSummaryCard sum={recordSummary(run)} />
      {!run.intervals && <RunDebrief run={run} runs={runs} />}
      <RunTagsPicker run={run} />
      {points.length > 1 ? (
        <LazyRunMap points={points} className="h-80" targetPaceS={run.targetPaceS} />
      ) : (
        <p className="border border-dashed border-line p-6 text-center text-[0.625rem] uppercase tracking-[0.25em] text-dim">
          {run.source === 'manual' ? 'Registro manual · sin ruta' : 'Sin ruta GPS'}
        </p>
      )}
      {points.length > 1 && <KmPaceChart points={points} splitsMs={run.splitsMs} totalMs={run.durationMs} targetPaceS={run.targetPaceS} />}
      <SplitsTable splits={splits} points={points.length ? points : [{ e: 0, d: 0 }]} totalMs={run.durationMs} />
      {run.laps && <LapsTable laps={run.laps} endMs={run.durationMs} endM={run.distanceM} />}
      {points.length > 1 && run.kg > 0 && <KcalMinuteChart points={points} kg={run.kg} activeMs={run.durationMs} />}
      <HudFrame label="Parámetros" accent="line">
        <dl>
          <KV k="Peso al correr" v={`${dec(run.kg)} KG`} />
          <KV k="Meta" v={run.goal ? fmtGoal(run.goal) : 'Libre'} />
          <KV k="Liebre" v={run.targetPaceS ? `${fmtPace(run.targetPaceS)} /KM` : '—'} />
          <KV k="Intervalos" v={run.intervals ? `${fmtDuration(run.intervals.workS * 1000)}/${fmtDuration(run.intervals.restS * 1000)} ×${run.intervals.rounds}` : '—'} />
          <KV k="Mejor 1K" v={run.best1kMs ? fmtDuration(run.best1kMs) : '—'} tone="text-ok" />
          <KV k="Mejor 5K" v={run.best5kMs ? fmtDuration(run.best5kMs) : '—'} tone="text-ok" />
        </dl>
      </HudFrame>
      <Button size="lg" onClick={() => setSharing(true)}>
        Compartir carrera
      </Button>
      <ShareSheet open={sharing} onClose={() => setSharing(false)} spec={spec} filename={`deficit-os-carrera-${run.date}.png`} title="Tarjeta de carrera" />
      <ConfirmButton
        onConfirm={() => {
          deleteRun(run.id);
          onClose();
        }}
        armedLabel="Se borra para siempre. Confirmá"
      >
        Eliminar carrera
      </ConfirmButton>
    </div>
  );
}
