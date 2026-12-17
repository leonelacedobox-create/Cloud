import { useMemo, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { linear, niceMax, ticks } from '@/core/chart/scale';
import type { RunRecord } from '@/core/run/record';
import { yearKm } from '@/core/run/yearKm';
import { dayKey } from '@/core/time/dates';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { useCrosshair } from './useCrosshair';
import { dec } from '@/core/format/number';

const H = 160;
const M = { l: 30, r: 6, t: 12, b: 20 };
const MON = ['E', 'F', 'M', 'A', 'M', 'J', 'J', 'A', 'S', 'O', 'N', 'D'];
const MONTH = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];

/** Km por mes del año contra el año pasado: barras (este año) y marcas (el anterior). */
export function YearKmChart({ runs }: { runs: readonly RunRecord[] }) {
  const today = dayKey();
  const y = useMemo(() => yearKm(runs, today), [runs, today]);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const [table, setTable] = useState(false);
  const diff = y.total - y.prevToDate;
  const curMonth = Number(today.slice(5, 7)) - 1;
  const empty = y.total === 0 && y.prevMonths.every((m) => m === 0);
  return (
    <HudFrame label={`Km del año · ${y.year}`} accent={diff >= 0 ? 'ok' : 'alert'}>
      <div className="mb-2 flex items-start justify-between gap-2">
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim" data-yearkm>
          <span className="text-2xl font-bold tabular-nums text-ink">{dec(y.total, 0)}</span> km · {dec(y.perWeek)} km/sem
          <span className={`block font-bold ${diff >= 0 ? 'text-ok' : 'text-alert'}`}>
            {diff >= 0 ? '▲ +' : '▼ −'}
            {dec(Math.abs(diff), 0)} km vs {y.year - 1} a esta fecha
          </span>
          <span className="block">Cierre proyectado: {dec(y.projected, 0)} km</span>
        </p>
        {!empty && (
          <button
            type="button"
            aria-pressed={table}
            onClick={() => setTable(!table)}
            className={`min-h-11 shrink-0 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${table ? 'border-ink text-ink' : 'border-line text-dim'}`}
          >
            {table ? 'Gráfico' : 'Tabla'}
          </button>
        )}
      </div>
      {empty ? (
        <p className="border-t border-line pt-3 text-xs uppercase tracking-[0.12em] text-dim" data-empty="yearkm">
          Sin km en {y.year} ni en {y.year - 1}. Cada salida suma una barra.
        </p>
      ) : (
      <>
      <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-2.5 w-2.5 bg-active" aria-hidden /> {y.year}
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-0.5 w-3.5 bg-ink" aria-hidden /> {y.year - 1}
        </li>
        {y.bestMonth !== null && (
          <li className="flex items-center gap-1.5">
            <span className="inline-block h-2.5 w-2.5 bg-ok" aria-hidden /> Mejor mes
          </li>
        )}
      </ul>
      {table ? (
        <table className="w-full text-left text-xs tabular-nums">
          <caption className="sr-only">Km por mes, este año y el anterior</caption>
          <thead className="hud-label">
            <tr>
              <th className="py-1 font-normal">Mes</th>
              <th className="py-1 text-right font-normal">{y.year}</th>
              <th className="py-1 text-right font-normal">{y.year - 1}</th>
            </tr>
          </thead>
          <tbody>
            {MONTH.map((name, i) => (
              <tr key={name} className="border-t border-line">
                <td className="py-1.5 text-dim">{name}</td>
                <td className={`py-1.5 text-right font-bold ${i === y.bestMonth ? 'text-ok' : 'text-ink'}`}>{i > curMonth ? '—' : dec(y.months[i]!)}</td>
                <td className="py-1.5 text-right text-dim">{dec(y.prevMonths[i]!)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot months={y.months} prev={y.prevMonths} cur={curMonth} best={y.bestMonth} width={width} year={y.year} />}
        </div>
      )}
      </>
      )}
    </HudFrame>
  );
}

function Plot({ months, prev, cur, best, width, year }: { months: number[]; prev: number[]; cur: number; best: number | null; width: number; year: number }) {
  const k = useUiScale();
  const yMax = niceMax(Math.max(10, ...months, ...prev) * 1.05, 3);
  const slot = (width - M.l - M.r) / 12;
  const bw = Math.max(4, Math.min(22, slot - 4));
  const cx = (i: number) => M.l + slot * i + slot / 2;
  const y = linear(0, yMax, H - M.b, M.t);
  const ch = useCrosshair(months.map((_, i) => cx(i)));
  const s = ch.sel;
  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label="Km por mes de este año y del anterior. Flechas para recorrer."
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        {ticks(0, yMax, 3).map((t) => (
          <g key={t}>
            <line x1={M.l} x2={width - M.r} y1={y(t)} y2={y(t)} stroke="var(--color-line)" />
            <text x={M.l - 5} y={y(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {t}
            </text>
          </g>
        ))}
        {months.map((v, i) => {
          const top = y(v);
          const h = Math.max(v > 0 ? 1 : 0, H - M.b - top);
          const future = i > cur;
          return (
            <g key={i} opacity={s === null || s === i ? 1 : 0.45}>
              {!future && (
                i === cur ? (
                  <rect x={cx(i) - bw / 2 + 1} y={top + 1} width={bw - 2} height={Math.max(0, h - 1)} rx={2} fill="var(--color-active)" fillOpacity={0.25} stroke="var(--color-active)" strokeWidth={2} />
                ) : (
                  <rect x={cx(i) - bw / 2} y={top} width={bw} height={h} rx={2} fill={i === best ? 'var(--color-ok)' : 'var(--color-active)'} />
                )
              )}
              {prev[i]! > 0 && <line x1={cx(i) - bw / 2 - 2} x2={cx(i) + bw / 2 + 2} y1={y(prev[i]!)} y2={y(prev[i]!)} stroke="var(--color-ink)" strokeWidth={2} />}
              <text x={cx(i)} y={H - 6} textAnchor="middle" fontSize={8} fill={i === cur ? 'var(--color-ink)' : 'var(--color-dim)'}>
                {MON[i]}
              </text>
            </g>
          );
        })}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {s !== null && (
        <div className="pointer-events-none absolute top-0 min-w-28 border border-line bg-void/95 px-2.5 py-2" style={cx(s) > width / 2 ? { right: (width - cx(s)) * k + 12 } : { left: cx(s) * k + 12 }} role="status">
          <p className="hud-label mb-1">{MONTH[s]}</p>
          <p className="text-sm font-bold tabular-nums text-ink">
            {s > cur ? '—' : dec(months[s]!)} <span className="text-[0.5625rem] font-normal text-dim">KM {year}</span>
          </p>
          <p className="text-[0.625rem] tabular-nums text-dim">
            {dec(prev[s]!)} km {year - 1}
          </p>
        </div>
      )}
    </div>
  );
}
