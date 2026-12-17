import { useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { heatmap, type CellState, type HeatCell } from '@/core/discipline/heatmap';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { addDays, dayKey, fmtDay, parseDayKey } from '@/core/time/dates';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { dec, int, pct } from '@/core/format/number';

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
  /** día con el foco del teclado (una sola parada de tabulación para toda la grilla) */
  const [cursor, setCursor] = useState<string | null>(null);
  const grid = useRef<HTMLDivElement>(null);
  if (!d) return null;
  const today = dayKey();
  const h = heatmap(d.ledger, today, missionStartDay(d.src.profile), WEEKS);
  const cells = h.weeks.flat();
  const byDay = new Map(cells.map((c) => [c.day, c]));
  const pickable = (c: HeatCell | undefined): c is HeatCell => !!c && c.state !== 'future';
  const focusDay = cursor && byDay.has(cursor) ? cursor : (sel?.day ?? today);
  const pick = (c: HeatCell | null) => {
    setSel(c);
    if (c) setCursor(c.day);
  };
  const move = (k: string, delta: number) => {
    const next = byDay.get(addDays(k, delta));
    if (!pickable(next)) return;
    setCursor(next.day);
    grid.current?.querySelector<HTMLElement>(`[data-day="${next.day}"]`)?.focus();
  };
  // teclado: flechas por día y semana, Inicio/Fin, Enter o espacio elige
  const onKey = (e: KeyboardEvent<HTMLDivElement>) => {
    const step: Record<string, number> = { ArrowUp: -1, ArrowDown: 1, ArrowLeft: -7, ArrowRight: 7 };
    if (e.key in step) {
      e.preventDefault();
      move(focusDay, step[e.key]!);
    } else if (e.key === 'Home' || e.key === 'End') {
      e.preventDefault();
      const list = cells.filter(pickable);
      const c = e.key === 'Home' ? list[0] : list.at(-1);
      if (c) move(c.day, 0);
    } else if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      const c = byDay.get(focusDay);
      if (pickable(c)) pick(sel?.day === c.day ? null : c);
    }
  };
  // toque: el día más cercano al dedo (las celdas miden 12–16 px: no hace falta acertarle exacto)
  const onTap = (e: PointerEvent<HTMLDivElement>) => {
    let best: HeatCell | null = null;
    let bestD = Infinity;
    for (const el of grid.current?.querySelectorAll<HTMLElement>('[data-day]') ?? []) {
      const c = byDay.get(el.dataset.day!);
      if (!pickable(c)) continue;
      const r = el.getBoundingClientRect();
      const dist = Math.hypot(e.clientX - (r.left + r.width / 2), e.clientY - (r.top + r.height / 2));
      if (dist < bestD) [best, bestD] = [c, dist];
    }
    if (best && bestD <= 28) pick(sel?.day === best.day ? null : best);
  };
  // control equivalente de 44 px: día anterior / siguiente sin tener que acertarle a la celda
  const step = (delta: number) => {
    const next = sel && byDay.get(addDays(sel.day, delta));
    if (pickable(next ?? undefined)) pick(next!);
  };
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
          <p className="text-xl font-bold tabular-nums text-ink">{h.stats.rate === null ? '—' : pct(h.stats.rate * 100)}</p>
        </div>
      </div>

      <div
        ref={grid}
        role="grid"
        aria-label={`Calendario de disciplina: ${WEEKS} semanas. Flechas para moverte por los días, Enter para ver el detalle.`}
        onKeyDown={onKey}
        onPointerUp={onTap}
        className="grid cursor-pointer touch-manipulation gap-[3px]"
        style={{ gridTemplateColumns: `0.875rem repeat(${WEEKS}, minmax(0, 1fr))` }}
      >
        <div role="presentation" className="contents" aria-hidden="true">
          <span />
          {h.weeks.map((_, w) => (
            <span key={w} className="h-3 overflow-visible whitespace-nowrap text-[0.5625rem] leading-3 tracking-[0.05em] text-dim">
              {h.months.find((m) => m.col === w)?.label ?? ''}
            </span>
          ))}
        </div>
        {DOW.map((lbl, r) => (
          <Row key={r} r={r} lbl={lbl} long={DOW_LONG[r]!} weeks={h.weeks} sel={sel} focusDay={focusDay} />
        ))}
      </div>

      <ul className="mt-3 flex flex-wrap gap-x-3 gap-y-1 text-[0.5625rem] uppercase tracking-[0.12em] text-dim">
        {LEGEND.map((s) => (
          <li key={s} className="flex items-center gap-1.5">
            <span className={`size-2.5 ${CELL[s]}`} /> {STATE_TEXT[s]}
          </li>
        ))}
      </ul>

      <Detail cell={sel} onStep={step} canStep={(delta) => !!sel && pickable(byDay.get(addDays(sel.day, delta)))} />
    </HudFrame>
  );
}

function Row({ r, lbl, long, weeks, sel, focusDay }: { r: number; lbl: string; long: string; weeks: HeatCell[][]; sel: HeatCell | null; focusDay: string }) {
  return (
    <div role="row" className="contents">
      <span role="rowheader" className="flex items-center text-[0.5rem] text-dim">
        <span aria-hidden="true">{lbl}</span>
        <span className="sr-only">{long}</span>
      </span>
      {weeks.map((col) => {
        const c = col[r]!;
        const on = sel?.day === c.day;
        return (
          <span
            key={c.day}
            role="gridcell"
            data-day={c.day}
            tabIndex={c.day === focusDay ? 0 : -1}
            aria-label={`${fmtDay(c.day)}: ${STATE_TEXT[c.state]}`}
            aria-selected={on}
            aria-disabled={c.state === 'future' || undefined}
            className={`aspect-square w-full outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-brand ${CELL[c.state]} ${on ? 'outline-2 outline-offset-1 outline-ink' : ''}`}
          />
        );
      })}
    </div>
  );
}

function Detail({ cell, onStep, canStep }: { cell: HeatCell | null; onStep: (delta: number) => void; canStep: (delta: number) => boolean }) {
  if (!cell) return <p className="mt-3 text-xs uppercase tracking-[0.15em] text-dim">Tocá un día para ver el detalle.</p>;
  const v = cell.verdict;
  const dow = DOW_LONG[(parseDayKey(cell.day).getDay() + 6) % 7];
  const tone = cell.state.startsWith('ok') ? 'text-ok' : cell.state.startsWith('fail') ? 'text-alert' : cell.state === 'today' ? 'text-active' : 'text-dim';
  return (
    <div className="mt-3 flex gap-3 border-t border-line pt-3 text-[0.6875rem] uppercase tracking-[0.1em]">
      <div className="flex shrink-0 gap-1" data-day-step>
        <button type="button" disabled={!canStep(-1)} onClick={() => onStep(-1)} aria-label="Día anterior" className="flex size-11 items-center justify-center border border-line text-base text-ink disabled:opacity-30">
          ‹
        </button>
        <button type="button" disabled={!canStep(1)} onClick={() => onStep(1)} aria-label="Día siguiente" className="flex size-11 items-center justify-center border border-line text-base text-ink disabled:opacity-30">
          ›
        </button>
      </div>
      <div className="min-w-0 flex-1" role="status">
        <p className="flex flex-wrap justify-between gap-x-2">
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
              {int(v.eaten)} / {int(v.limit + v.burned)} kcal · {dec(v.kmRun)} km
            </p>
            {v.reasons.length > 0 && (
              <p className="mt-1 font-semibold text-alert">
                {v.reasons.map((r) => REASON_TEXT[r]).join(' · ')} · +{dec(v.penaltyKm)} km de deuda
              </p>
            )}
          </>
        )}
      </div>
    </div>
  );
}
