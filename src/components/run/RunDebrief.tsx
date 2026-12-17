import { HudFrame } from '@/components/hud/HudFrame';
import { debrief, type Delta } from '@/core/run/debrief';
import { fmtKm, fmtPace } from '@/core/run/format';
import type { RunRecord } from '@/core/run/record';
import { fmtDay, dayKey } from '@/core/time/dates';
import { int, pct } from '@/core/format/number';

const sign = (v: number) => (v > 0 ? '+' : v < 0 ? '−' : '±');

function DeltaTile({ label, d, text }: { label: string; d: Delta | null; text: (d: Delta) => string }) {
  const tone = !d ? 'text-dim' : d.diff === 0 ? 'text-ink' : d.better ? 'text-ok' : 'text-alert';
  return (
    <div className="min-w-0 border border-line bg-void p-2 text-center">
      <p className="hud-label truncate">{label}</p>
      <p className={`mt-1 text-lg font-bold leading-none tabular-nums ${tone}`}>
        {d ? (
          <>
            <span aria-hidden>{d.diff === 0 ? '■' : d.better ? '▲' : '▼'} </span>
            {text(d)}
          </>
        ) : (
          '—'
        )}
      </p>
    </div>
  );
}

/** Lo que dejó la carrera contra tu historial: la anterior, el mes y tu ritmo. */
export function RunDebrief({ run, runs }: { run: RunRecord; runs: readonly RunRecord[] }) {
  const d = debrief(run, runs);
  const month = runs
    .filter((r) => r.id !== run.id && new Date(r.startedAt).getMonth() === new Date(run.startedAt).getMonth() && new Date(r.startedAt).getFullYear() === new Date(run.startedAt).getFullYear())
    .concat(run)
    .sort((a, b) => b.distanceM - a.distanceM)
    .slice(0, 31);
  const max = month[0]?.distanceM || 1;
  return (
    <HudFrame label="Informe visual" accent={d.prev ? (d.prev.distance.better ? 'ok' : 'alert') : 'active'}>
      <p className="hud-label mb-2">{d.prev ? `Contra la anterior · ${fmtDay(dayKey(new Date(d.prev.date))).slice(0, 5)}` : 'Primera carrera registrada: es la vara a superar'}</p>
      <div className="grid grid-cols-3 gap-2" data-debrief>
        <DeltaTile label="Dist. km" d={d.prev?.distance ?? null} text={(x) => `${sign(x.diff)}${fmtKm(Math.abs(x.diff))}`} />
        <DeltaTile label="Ritmo /km" d={d.prev?.pace ?? null} text={(x) => `${sign(x.diff)}${fmtPace(Math.abs(x.diff) || null).replace('--:--', '0:00')}`} />
        <DeltaTile label="Kcal" d={d.prev?.kcal ?? null} text={(x) => `${sign(x.diff)}${int(Math.abs(x.diff))}`} />
      </div>
      <div className="mt-3">
        <p className="text-xs uppercase tracking-[0.12em] text-dim">
          <span className={`font-bold ${d.monthRank.pos === 1 ? 'text-ok' : 'text-ink'}`}>#{d.monthRank.pos}</span> de {d.monthRank.of} en distancia este mes
          {d.monthRank.pos === 1 && d.monthRank.of > 1 ? ' · la más larga' : ''}
        </p>
        <div className="mt-1.5 flex h-8 items-end gap-0.5" role="img" aria-label={`Carreras del mes ordenadas por distancia; esta es la número ${d.monthRank.pos}`}>
          {month.map((r) => (
            <span key={r.id} className={`min-w-0 flex-1 ${r.id === run.id ? 'bg-active' : 'bg-line'}`} style={{ height: `${Math.max(8, (r.distanceM / max) * 100)}%` }} />
          ))}
        </div>
      </div>
      {d.paceBeatPct !== null && (
        <div className="mt-3">
          <p className="text-xs uppercase tracking-[0.12em] text-dim">
            Ritmo mejor que el <span className={`font-bold tabular-nums ${d.paceBeatPct >= 50 ? 'text-ok' : 'text-alert'}`}>{pct(d.paceBeatPct)}</span> de tus carreras
          </p>
          <div className="mt-1 h-1.5 bg-line" aria-hidden>
            <div className={`h-full ${d.paceBeatPct >= 50 ? 'bg-ok' : 'bg-alert'}`} style={{ width: `${d.paceBeatPct}%` }} />
          </div>
        </div>
      )}
      <p className="mt-3 text-xs font-bold uppercase tracking-[0.12em] text-ok">≈ {d.fatG} g de grasa fuera</p>
    </HudFrame>
  );
}
