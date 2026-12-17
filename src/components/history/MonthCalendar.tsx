import { HudFrame } from '@/components/hud/HudFrame';
import { ReportBody } from '@/components/mission/ReportBody';
import { Sheet } from '@/components/ui/Sheet';
import { DateJump } from './DateJump';
import type { CellState } from '@/core/discipline/heatmap';
import { monthLabel, monthOf, monthView, shiftMonth, WEEKDAY_NAMES, WEEKDAYS, type MonthCell, type MonthKey } from '@/core/history/month';
import { stepDay } from '@/core/history/jump';
import { fmtDuration, fmtSpeed, speedUnitLabel } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { onDate } from '@/core/time/byDate';
import { dayKey, fmtDay, parseDayKey, type DayKey } from '@/core/time/dates';
import { calendarStore, closeDay, openDay, showMonth } from '@/state/calendar';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { reportFor } from '@/state/report';
import { runsStore } from '@/state/runs';
import { settingsStore } from '@/state/settings';
import { weightsStore } from '@/state/weights';

const CELL: Record<CellState, string> = {
  none: 'border-line bg-void text-dim',
  ok: 'border-ok/60 bg-ok/20 text-ink',
  'ok-hi': 'border-ok bg-ok text-void',
  fail: 'border-alert/60 bg-alert/20 text-ink',
  'fail-hi': 'border-alert bg-alert text-void',
  today: 'border-2 border-active bg-void text-active',
  future: 'border-line/50 bg-transparent text-mute',
};
const STATE_TEXT: Record<CellState, string> = {
  none: 'sin juzgar',
  ok: 'cumplido',
  'ok-hi': 'cumplido con 5 km o más',
  fail: 'fallido',
  'fail-hi': 'fallido por dos motivos o más',
  today: 'hoy, en curso',
  future: 'futuro',
};
/** marca que no depende del color: se lee igual en gris (modo inactivo) y con daltonismo */
const GLYPH: Record<CellState, string> = { none: '', ok: '✓', 'ok-hi': '✓', fail: '✕', 'fail-hi': '✕', today: '', future: '' };
const LEGEND: { s: CellState; label: string }[] = [
  { s: 'ok', label: 'Cumplido' },
  { s: 'ok-hi', label: '≥5 km' },
  { s: 'fail', label: 'Fallido' },
  { s: 'fail-hi', label: '2+ motivos' },
  { s: 'today', label: 'Hoy' },
];

const n1 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const kmShort = (km: number) => (km >= 10 ? String(Math.round(km)) : n1(km));
const weekday = (day: DayKey) => WEEKDAY_NAMES[(parseDayKey(day).getDay() + 6) % 7]!;
const longDay = (day: DayKey) => `${weekday(day)} ${Number(day.slice(8))} de ${monthLabel(monthOf(day)).split(' ')[0]!.toLowerCase()}`;

function cellLabel(c: MonthCell): string {
  const parts = [longDay(c.day), STATE_TEXT[c.state]];
  if (c.km > 0) parts.push(`${n1(c.km)} km`);
  if (c.kg !== null) parts.push(`pesaje ${n1(c.kg)} kg`);
  return parts.join(', ');
}

/** Detalle de un día: su reporte de campo y sus carreras. */
function DaySheet({ day, min, onClose, onOpen }: { day: DayKey; min: DayKey; onClose: () => void; onOpen: (id: string) => void }) {
  const d = useDiscipline();
  const runs = useStore(runsStore);
  const { speedUnit } = useStore(settingsStore);
  const today = dayKey();
  const r = d ? reportFor(d, day, today) : null;
  const list = onDate(runs, day);
  const prev = stepDay(day, -1, min, today);
  const next = stepDay(day, 1, min, today);
  const step = 'flex min-h-11 flex-1 items-center justify-center border border-line px-2 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-ink active:bg-void disabled:opacity-30';
  return (
    <Sheet open title={`${weekday(day)} ${fmtDay(day)}`} onClose={onClose} tone={r?.report.status === 'ok' ? 'ok' : r?.report.status === 'fail' || r?.report.status === 'risk' ? 'alert' : 'brand'}>
      {/* ← → recorren los días sin cerrar la hoja */}
      <div
        data-day-sheet={day}
        onKeyDown={(e) => {
          const to = e.key === 'ArrowLeft' ? prev : e.key === 'ArrowRight' ? next : null;
          if (!to || (e.target as HTMLElement).closest('input, textarea')) return;
          e.preventDefault();
          openDay(to);
        }}
      >
        <div className="mb-3 flex gap-2">
          <button type="button" disabled={!prev} onClick={() => prev && openDay(prev)} aria-label="Día anterior" className={step}>
            ‹ Anterior
          </button>
          <button type="button" disabled={!next} onClick={() => next && openDay(next)} aria-label="Día siguiente" className={step}>
            Siguiente ›
          </button>
        </div>
        {r ? <ReportBody key={day} rep={r.report} date={fmtDay(day)} live={day === today} /> : <p className="text-xs uppercase tracking-[0.12em] text-dim">Antes de la misión: sin veredicto.</p>}
        {list.length > 0 && (
          <div className="mt-4">
            <p className="hud-label">Carreras del día</p>
            <ul className="mt-1">
              {list.map((x) => (
                <li key={x.id}>
                  <button
                    type="button"
                    onClick={() => {
                      onClose();
                      onOpen(x.id);
                    }}
                    className="flex min-h-11 w-full items-baseline justify-between gap-3 border-b border-line py-2 text-left text-xs font-bold tabular-nums last:border-b-0 active:bg-void"
                  >
                    <span className="text-active">{(x.distanceM / 1000).toFixed(2).replace('.', ',')} km</span>
                    <span className="text-dim">
                      {fmtDuration(x.durationMs)} · {fmtSpeed(x.avgPaceS, speedUnit)} {speedUnitLabel(speedUnit)} ›
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}
      </div>
    </Sheet>
  );
}

/** Calendario mensual: cada día con su veredicto, los km y el pesaje; tocar abre el detalle. */
export function MonthCalendar({ onOpen }: { onOpen: (runId: string) => void }) {
  const d = useDiscipline();
  const runs = useStore(runsStore);
  const weights = useStore(weightsStore);
  const today = dayKey();
  // en memoria y fuera del componente: volver de una carrera no te tira al mes actual, y se puede saltar desde otra pantalla
  const nav = useReadable(calendarStore);
  if (!d) return null;
  const start = missionStartDay(d.src.profile);
  const minDay = [start, runs[0]?.date, weights[0]?.date].filter((x): x is string => !!x).sort()[0] ?? today;
  const minMonth = monthOf(minDay);
  const maxMonth = monthOf(today);
  const clamp = (m: MonthKey) => (m < minMonth ? minMonth : m > maxMonth ? maxMonth : m);
  const month = clamp(nav.month ?? maxMonth);
  const sel = nav.day && nav.day >= minDay && nav.day <= today ? nav.day : null;
  const v = monthView(month, { ledger: d.ledger, today, start, runs, weights });
  const s = v.stats;
  const accent = s.rate === null ? 'line' : s.rate >= 0.8 ? 'ok' : s.rate >= 0.5 ? 'active' : 'alert';
  const go = (n: number) => showMonth(clamp(shiftMonth(month, n)));

  return (
    <>
      <DateJump start={start} min={minDay} />
      <HudFrame label="Calendario" accent={accent}>
        <div className="flex items-center justify-between gap-2">
          <button type="button" onClick={() => go(-1)} disabled={month <= minMonth} aria-label="Mes anterior" className="flex size-11 items-center justify-center border border-line text-lg text-ink disabled:opacity-30">
            ‹
          </button>
          <p className="text-center text-sm font-black uppercase tracking-[0.15em] text-ink" aria-live="polite" data-month={month}>
            {monthLabel(month)}
          </p>
          <button type="button" onClick={() => go(1)} disabled={month >= maxMonth} aria-label="Mes siguiente" className="flex size-11 items-center justify-center border border-line text-lg text-ink disabled:opacity-30">
            ›
          </button>
        </div>

        <dl className="mt-3 grid grid-cols-2 gap-1.5 text-center min-[300px]:grid-cols-4" data-month-stats data-stats4>
          <div className="min-w-0 border border-line bg-void px-0.5 py-1.5">
            <dt className="text-[0.5625rem] uppercase text-dim">Cumplidos</dt>
            <dd className="text-sm font-bold tabular-nums text-ok">{s.ok}</dd>
          </div>
          <div className="min-w-0 border border-line bg-void px-0.5 py-1.5">
            <dt className="text-[0.5625rem] uppercase text-dim">Fallidos</dt>
            <dd className={`text-sm font-bold tabular-nums ${s.fail ? 'text-alert' : 'text-dim'}`}>{s.fail}</dd>
          </div>
          <div className="min-w-0 border border-line bg-void px-0.5 py-1.5">
            <dt className="text-[0.5625rem] uppercase text-dim">Km</dt>
            <dd className="text-sm font-bold tabular-nums text-active">{kmShort(s.km)}</dd>
          </div>
          <div className="min-w-0 border border-line bg-void px-0.5 py-1.5">
            <dt className="text-[0.5625rem] uppercase text-dim">Peso</dt>
            <dd className={`text-sm font-bold tabular-nums ${s.kgDelta === null ? 'text-dim' : s.kgDelta < 0 ? 'text-ok' : s.kgDelta > 0 ? 'text-alert' : 'text-ink'}`}>
              {s.kgDelta === null ? '—' : `${s.kgDelta > 0 ? '+' : s.kgDelta < 0 ? '−' : ''}${n1(Math.abs(s.kgDelta))}`}
            </dd>
          </div>
        </dl>

        <div className="mt-3 grid grid-cols-7 gap-1" role="group" aria-label={`Días de ${monthLabel(month)}`}>
          {WEEKDAYS.map((w, i) => (
            <span key={i} aria-hidden className="pb-0.5 text-center text-[0.5625rem] font-bold uppercase text-dim">
              {w}
            </span>
          ))}
          {v.weeks.map((row) => (
            <div key={row[0]!.day} className="contents">
              {row.map((c) =>
                !c.inMonth ? (
                  <span key={c.day} aria-hidden className="h-12" />
                ) : (
                  <span key={c.day} className="min-w-0">
                    <button
                      type="button"
                      disabled={c.state === 'future'}
                      onClick={() => openDay(c.day)}
                      aria-label={cellLabel(c)}
                      data-cell={c.day}
                      data-state={c.state}
                      className={`flex h-12 w-full min-w-0 flex-col items-start justify-between border px-0.5 py-0.5 ${CELL[c.state]}`}
                    >
                      <span className="flex w-full items-start justify-between leading-none">
                        <span className="text-xs font-bold tabular-nums">{Number(c.day.slice(8))}</span>
                        <span aria-hidden className="text-[0.5625rem] font-bold">
                          {GLYPH[c.state]}
                        </span>
                      </span>
                      <span className="flex w-full min-w-0 items-end justify-between gap-0.5 text-[0.5625rem] font-bold leading-none tabular-nums">
                        <span aria-hidden className={c.kg !== null ? 'mb-px size-1.5 shrink-0 bg-current' : ''} />
                        {c.km > 0 && <span className="truncate">{kmShort(c.km)}</span>}
                      </span>
                    </button>
                  </span>
                ),
              )}
            </div>
          ))}
        </div>

        <ul className="mt-3 flex flex-wrap gap-x-3 gap-y-1.5 text-[0.5625rem] uppercase tracking-[0.1em] text-dim" aria-label="Referencias">
          {LEGEND.map((l) => (
            <li key={l.s} className="flex items-center gap-1.5">
              <span aria-hidden className={`flex size-3.5 items-center justify-center border text-[0.5rem] font-bold leading-none ${CELL[l.s]}`}>
                {GLYPH[l.s]}
              </span>
              {l.label}
            </li>
          ))}
          <li className="flex items-center gap-1.5">
            <span aria-hidden className="size-1.5 bg-ink" /> Pesaje
          </li>
          <li>N = km corridos</li>
        </ul>
        <p className="mt-2 text-[0.625rem] uppercase tracking-[0.1em] text-dim">
          {s.runs} {s.runs === 1 ? 'salida' : 'salidas'} · {s.weighs} {s.weighs === 1 ? 'pesaje' : 'pesajes'}
          {s.rate !== null && ` · ${Math.round(s.rate * 100)} % cumplido`}
        </p>
        {sel && <DaySheet day={sel} min={minDay} onClose={closeDay} onOpen={onOpen} />}
      </HudFrame>
    </>
  );
}
