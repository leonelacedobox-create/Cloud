import { useMemo } from 'react';
import { LazyRunMap } from '@/components/map/LazyRunMap';
import { RunSummaryCard } from '@/components/run/RunSummaryCard';
import { SplitsTable } from '@/components/run/SplitsTable';
import { Button } from '@/components/ui/Button';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { KV } from '@/components/ui/KV';
import { HudFrame } from '@/components/hud/HudFrame';
import { decodeRoute, recordSplits, recordSummary, type RunRecord } from '@/core/run/record';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { fmtGoal } from '@/core/run/goal';
import { deleteRun } from '@/state/runs';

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

  return (
    <div className="flex flex-col gap-4 p-4 pb-24">
      <Button tone="ghost" onClick={onClose} className="w-auto self-start px-4">
        ← Volver
      </Button>
      <RunSummaryCard sum={recordSummary(run)} />
      {points.length > 1 ? (
        <LazyRunMap points={points} className="h-80" targetPaceS={run.targetPaceS} />
      ) : (
        <p className="border border-dashed border-line p-6 text-center text-[10px] uppercase tracking-[0.25em] text-mute">
          {run.source === 'manual' ? 'Registro manual · sin ruta' : 'Sin ruta GPS'}
        </p>
      )}
      <SplitsTable splits={splits} points={points.length ? points : [{ e: 0, d: 0 }]} totalMs={run.durationMs} />
      <HudFrame label="Parámetros" accent="line">
        <dl>
          <KV k="Peso al correr" v={`${run.kg.toFixed(1)} KG`} />
          <KV k="Meta" v={run.goal ? fmtGoal(run.goal) : 'Libre'} />
          <KV k="Liebre" v={run.targetPaceS ? `${fmtPace(run.targetPaceS)} /KM` : '—'} />
          <KV k="Intervalos" v={run.intervals ? `${fmtDuration(run.intervals.workS * 1000)}/${fmtDuration(run.intervals.restS * 1000)} ×${run.intervals.rounds}` : '—'} />
          <KV k="Mejor 1K" v={run.best1kMs ? fmtDuration(run.best1kMs) : '—'} tone="text-ok" />
          <KV k="Mejor 5K" v={run.best5kMs ? fmtDuration(run.best5kMs) : '—'} tone="text-ok" />
        </dl>
      </HudFrame>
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
