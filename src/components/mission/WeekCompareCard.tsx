import { HudFrame } from '@/components/hud/HudFrame';
import { VERDICT_TEXT, weekCompare, type WeekAvg } from '@/core/mission/weekCompare';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';
import { dec } from '@/core/format/number';

const kg = (v: number) => dec(v, 2);
const TONE = { advance: 'ok', stalled: 'active', regress: 'alert' } as const;
const COLOR = { ok: 'text-ok', active: 'text-active', alert: 'text-alert', line: 'text-dim' } as const;

function Col({ label, w }: { label: string; w: WeekAvg }) {
  return (
    <div>
      <dt className="hud-label">{label}</dt>
      <dd className="text-2xl font-bold tabular-nums">{w.avg === null ? '—' : dec(w.avg)}</dd>
      <dd className="text-[0.625rem] uppercase tracking-[0.1em] text-dim">
        {fmtDay(w.from).slice(0, 5)}–{fmtDay(w.to).slice(0, 5)} · {w.n} pesaje{w.n === 1 ? '' : 's'}
      </dd>
    </div>
  );
}

/** Comparador brutal: promedio de esta semana contra la pasada. Avance real, estancado o retroceso. */
export function WeekCompareCard({ m }: { m: MissionView }) {
  const r = weekCompare(m.weights, dayKey());
  const tone = r.verdict ? TONE[r.verdict] : 'line';
  const need = m.plan.daysLeft > 0 ? (m.plan.kgToLose / m.plan.daysLeft) * 7 : null;
  return (
    <HudFrame label="Semana vs. semana" accent={tone}>
      <dl className="grid grid-cols-2 gap-3">
        <Col label="Semana pasada" w={r.previous} />
        <Col label="Esta semana" w={r.current} />
      </dl>
      {r.verdict && r.delta !== null ? (
        <div className="mt-3 border-t border-line pt-3">
          <p className={`text-xl font-black uppercase ${COLOR[tone]}`}>
            {VERDICT_TEXT[r.verdict].title} · {r.delta > 0 ? '+' : r.delta < 0 ? '−' : '±'}
            {kg(Math.abs(r.delta))} kg
          </p>
          <p className="mt-1 text-xs font-semibold uppercase tracking-[0.08em] text-ink">{VERDICT_TEXT[r.verdict].body}</p>
        </div>
      ) : (
        <p className="mt-3 border-t border-line pt-3 text-xs uppercase tracking-[0.1em] text-dim">
          Hace falta al menos un pesaje en cada semana para comparar. {r.current.n ? '' : 'Esta semana todavía no te pesaste.'}
        </p>
      )}
      {need !== null && !m.accomplished && (
        <p className={`mt-2 text-[0.625rem] uppercase tracking-[0.12em] ${r.delta === null ? 'text-dim' : -r.delta >= need ? 'text-ok' : 'text-alert'}`}>
          Exigido por el plan: −{kg(need)} kg por semana
          {r.delta !== null && (-r.delta >= need ? ' · ritmo cumplido' : ' · por debajo de lo exigido')}
        </p>
      )}
    </HudFrame>
  );
}
