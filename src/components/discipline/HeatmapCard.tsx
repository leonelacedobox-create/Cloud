import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { heatmap, type CellState, type HeatCell } from '@/core/discipline/heatmap';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { dayKey, fmtDay, parseDayKey } from '@/core/time/dates';
import { missionStartDay, useDiscipline } from '@/state/ledger';

const WEEKS = 16;
const DOW = ['L', '', 'M', '', 'V', '', 'D'];
const DOW_LONG = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];

const CELL: Record<CellState, string> = {
  none: 'bg-void border border-line',
  ok: 'bg-ok/45',
  'ok-hi': 'bg-ok',
  fail: 'bg-alert/45',
  'fail-hi': 'bg-alert',
  today: 'bg-void border-2 border-active',
  future: 'bg-transparent border border-line/40',
};

const STATE_TEXT: Record<CellState, string> = {
  none: 'Sin datos',
  ok: 'Cumplido',
  'ok-hi': 'Cumplido · ≥5 km',
  fail: 'Fallado',
  'fail-hi': 'Fallado · 2+ motivos',
  today: 'Hoy · en curso',
  future: 'Futuro',
};

const LEGEND: CellState[] = ['none', 'ok', 'ok-hi', 'fail', 'fail-hi'];

/** Calendario de disciplina tipo contribuciones: negro sin datos, verde cumplido, rojo fallado. */
export function HeatmapCard() {
  const d = useDiscipline();
  const [sel, setSel] = useState<HeatCell | null>(null);
  if (!d) return null;
  const today = dayKey();
  const h = heatmap(d.ledger, today, missionStartDay(d.src.profile), WEEKS);
  const accent = h.stats.rate === null ? 'line' : h.stats.rate >= 0.8 ? 'ok' : h.stats.rate >= 0.5 ? 'active' : 'alert';

  return (
    <HudFrame label="Calendario de disciplina" accent={accent}>
      <div className="mb-3 flex flex-wrap items-end justify-between gap-x-4 gap-y-2">
        <dl className="flex gap-5">
          <div>
            <dt className="hud-label">Cumplidos</dt>
            <dd className="text-xl font-bold tabular-nums text-ok">{h.stats.ok}</dd>
          </div>
          <div>
            <dt className="hud-label">Fallados</dt>
            <dd className="text-xl font-bold tabular-nums text-alert">{h.stats.fail}</dd>
          </div>
        </dl>
        <div className="ml-auto text-right">
          <p className="hud-label">Efectividad · {WEEKS} sem</p>
          <p className="text-xl font-bold tabular-nums text-ink">{h.stats.rate === null ? '—' : `${Math.round(h.stats.rate * 100)}%`}</p>
        </div>
      </div>

      <div className="grid gap-[3px]" style={{ gridTemplateColumns: `0.875rem repeat(${WEEKS}, minmax(0, 1fr))` }}>
        <span />
        {h.weeks.map((_, w) => (
          <span key={w} className="h-3 overflow-visible whitespace-nowrap text-[0.5625rem] leading-3 tracking-[0.05em] text-dim">
            {h.months.find((m) => m.col === w)?.label ?? ''}
          </span>
        ))}
        {DOW.map((lbl, r) => (
          <Row key={r} r={r} lbl={lbl} weeks={h.weeks} sel={sel} onPick={setSel} />
        ))}
      </div>

      <ul className="mt-3 flex flex-wrap gap-x-3 gap-y-1 text-[0.5625rem] uppercase tracking-[0.12em] text-dim">
        {LEGEND.map((s) => (
          <li key={s} className="flex items-center gap-1.5">
            <span className={`size-2.5 ${CELL[s]}`} /> {STATE_TEXT[s]}
          </li>
        ))}
      </ul>

      <Detail cell={sel} />
    </HudFrame>
  );
}

function Row({ r, lbl, weeks, sel, onPick }: { r: number; lbl: string; weeks: HeatCell[][]; sel: HeatCell | null; onPick: (c: HeatCell | null) => void }) {
  return (
    <>
      <span className="flex items-center text-[0.5rem] text-dim">{lbl}</span>
      {weeks.map((col) => {
        const c = col[r]!;
        const on = sel?.day === c.day;
        return (
          <button
            key={c.day}
            type="button"
            disabled={c.state === 'future'}
            aria-label={`${fmtDay(c.day)}: ${STATE_TEXT[c.state]}`}
            aria-pressed={on}
            onClick={() => onPick(on ? null : c)}
            className={`aspect-square w-full ${CELL[c.state]} ${on ? 'outline-2 outline-offset-1 outline-ink' : ''}`}
          />
        );
      })}
    </>
  );
}

function Detail({ cell }: { cell: HeatCell | null }) {
  if (!cell) return <p className="mt-3 text-xs uppercase tracking-[0.15em] text-dim">Tocá un día para ver el detalle.</p>;
  const v = cell.verdict;
  const dow = DOW_LONG[(parseDayKey(cell.day).getDay() + 6) % 7];
  const tone = cell.state.startsWith('ok') ? 'text-ok' : cell.state.startsWith('fail') ? 'text-alert' : cell.state === 'today' ? 'text-active' : 'text-dim';
  return (
    <div className="mt-3 border-t border-line pt-3 text-[0.6875rem] uppercase tracking-[0.1em]" role="status">
      <p className="flex justify-between">
        <span className="text-ink">
          {dow} {fmtDay(cell.day)}
        </span>
        <span className={`font-bold ${tone}`}>
          {cell.state.startsWith('ok') ? '✔ ' : cell.state.startsWith('fail') ? '✘ ' : ''}
          {STATE_TEXT[cell.state]}
        </span>
      </p>
      {v && v.status !== 'void' && (
        <>
          <p className="mt-1 text-dim">
            {Math.round(v.eaten)} / {Math.round(v.limit + v.burned)} kcal · {v.kmRun.toFixed(1)} km
          </p>
          {v.reasons.length > 0 && (
            <p className="mt-1 font-semibold text-alert">
              {v.reasons.map((r) => REASON_TEXT[r]).join(' · ')} · +{v.penaltyKm.toFixed(1)} km de deuda
            </p>
          )}
        </>
      )}
    </div>
  );
}
