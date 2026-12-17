import { useMemo } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { fmtKm } from '@/core/run/format';
import { recordIssues, type RunRecord } from '@/core/run/record';
import { ISSUE_TEXT } from '@/core/run/routeCheck';
import { fmtDay } from '@/core/time/dates';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { deleteRun, markReviewed } from '@/state/runs';

/** Carreras guardadas que no pasan el filtro: borrarlas o dejarlas como revisadas. */
export function SuspectRunsCard({ runs }: { runs: readonly RunRecord[] }) {
  const list = useMemo(() => runs.map((r) => ({ r, issues: recordIssues(r) })).filter((x) => x.issues.length), [runs]);
  if (!list.length) return null;
  return (
    <HudFrame label={`Rutas sospechosas · ${list.length}`} accent="alert">
      <p className="mb-2 text-xs uppercase leading-relaxed tracking-[0.08em] text-dim">Inflan tus kcal y tus récords. Borralas o confirmá que fueron reales.</p>
      <ul className="space-y-3" data-suspects>
        {list.slice(0, 10).map(({ r, issues }) => (
          <li key={r.id} className="border-t border-line pt-2">
            <p className="text-sm font-bold tabular-nums">
              {fmtDay(r.date).slice(0, 5)} · {fmtKm(r.distanceM)} km
            </p>
            <p className="text-[0.625rem] uppercase leading-relaxed tracking-[0.08em] text-alert">{issues.map((i) => ISSUE_TEXT[i]).join(' ')}</p>
            <div className="mt-2 grid grid-cols-2 gap-2">
              <ConfirmButton onConfirm={() => deleteRun(r.id)} armedLabel="¿Borrar? Confirmá">
                Borrar
              </ConfirmButton>
              <button type="button" onClick={() => markReviewed(r.id)} className="min-h-11 border border-line text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
                Fue real
              </button>
            </div>
          </li>
        ))}
      </ul>
    </HudFrame>
  );
}
