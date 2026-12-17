import { HudFrame } from '@/components/hud/HudFrame';
import { bestWeekLoss, runRecords, type RunRecordKind } from '@/core/records/records';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { runsStore } from '@/state/runs';
import { weightsStore } from '@/state/weights';
import { PR_LABEL, prValue } from './prText';
import { dec } from '@/core/format/number';

const ORDER: RunRecordKind[] = ['best1k', 'best5k', 'longest', 'bestPace'];

/** Récords personales: carrera (tocar abre la carrera) y mejor semana de pérdida. */
export function RecordsCard({ onOpen }: { onOpen: (runId: string) => void }) {
  const runs = useStore(runsStore);
  const weights = useStore(weightsStore);
  const prs = runRecords(runs);
  const week = bestWeekLoss(weights, dayKey());

  return (
    <HudFrame label="Récords personales" accent="active">
      <div className="grid grid-cols-2 gap-2">
        {ORDER.map((k) => {
          const p = prs[k];
          return (
            <button
              key={k}
              type="button"
              disabled={!p}
              onClick={() => p && onOpen(p.runId)}
              className="flex min-h-20 flex-col items-start justify-between border border-line bg-void p-2.5 text-left active:border-active disabled:opacity-60"
            >
              <span className="hud-label">{PR_LABEL[k]}</span>
              <span className={`text-xl font-bold tabular-nums ${p ? 'text-active' : 'text-dim'}`}>{p ? prValue(k, p.value) : '—'}</span>
              <span className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">{p ? `${fmtDay(p.date)} ›` : 'Sin marca'}</span>
            </button>
          );
        })}
        <div className="col-span-2 flex min-h-16 items-center justify-between border border-line bg-void p-2.5">
          <div>
            <p className="hud-label">Mejor semana · pérdida</p>
            <p className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">{week ? `${fmtDay(week.from)} → ${fmtDay(week.to)}` : 'Pesate cada semana'}</p>
          </div>
          <p className={`text-2xl font-bold tabular-nums ${week ? 'text-ok' : 'text-dim'}`}>{week ? `−${dec(week.kg)} kg` : '—'}</p>
        </div>
      </div>
    </HudFrame>
  );
}
