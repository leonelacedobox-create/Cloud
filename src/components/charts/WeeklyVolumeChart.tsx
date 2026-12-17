import { useMemo, useState } from 'react';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { HudFrame } from '@/components/hud/HudFrame';
import { linear, ticks } from '@/core/chart/scale';
import { weeklyVolume, type WeekBar } from '@/core/chart/weeklyVolume';
import type { RunRecord } from '@/core/run/record';
import { addDays, daysBetween, dayKey, fmtDay } from '@/core/time/dates';
import { useCrosshair } from './useCrosshair';
import { dec, int, num } from '@/core/format/number';

const H = 170;
const M = { l: 30, r: 8, t: 16, b: 22 };
const GAP = 2;
const short = (k: string) => fmtDay(k).slice(0, 5);

/** Km por semana vs. meta del desafío de km (una marca por semana). */
export function WeeklyVolumeChart({ runs, since }: { runs: readonly RunRecord[]; since: string }) {
  const today = dayKey();
  const v = useMemo(() => weeklyVolume(runs, today, since), [runs, today, since]);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const [table, setTable] = useState(false);
  const cur = v.weeks.at(-1);
  const left = cur ? Math.max(0, cur.target - cur.km) : 0;
  const daysLeft = cur ? 7 - daysBetween(cur.ws, today) : 0;
  // sin un solo km en la ventana: un gráfico de ceros no dice nada
  const empty = v.weeks.every((w) => w.km === 0);

  return (
    <HudFrame label="Volumen semanal" accent={cur?.met ? 'ok' : 'active'}>
      <div className="mb-2 flex items-start justify-between gap-2">
        {cur && (
          <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
            Esta semana: <span className="font-bold tabular-nums text-ink">{dec(cur.km)}</span> / {num(cur.target)} km
            <span className={`block font-bold ${cur.met ? 'text-ok' : 'text-active'}`}>
              {cur.met ? '✔ Meta cumplida' : `Faltan ${dec(left)} km en ${daysLeft} día${daysLeft === 1 ? '' : 's'}`}
            </span>
          </p>
        )}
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
        <p className="border-t border-line pt-3 text-xs uppercase tracking-[0.12em] text-dim" data-empty="weekly">
          {v.weeks.length > 1 ? `Sin km en las últimas ${v.weeks.length} semanas.` : 'Sin km esta semana.'} El gráfico arranca con la primera carrera.
        </p>
      ) : (
      <>
      <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-2.5 w-2.5 bg-active" aria-hidden /> Km corridos
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-0.5 w-3.5 bg-ink" aria-hidden /> Meta semanal
        </li>
        <li className="ml-auto text-dim">Prom. {dec(v.avgKm)} km</li>
      </ul>
      {table ? (
        <WeekTable weeks={v.weeks} />
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot v={v} width={width} />}
        </div>
      )}
      </>
      )}
    </HudFrame>
  );
}

function Plot({ v, width }: { v: ReturnType<typeof weeklyVolume>; width: number }) {
  const k = useUiScale();
  const n = v.weeks.length;
  const slot = (width - M.l - M.r) / Math.max(1, n);
  const bw = Math.max(4, Math.min(34, slot - GAP * 2));
  const cx = (i: number) => M.l + slot * i + slot / 2;
  const y = linear(0, v.yMax, H - M.b, M.t);
  const ch = useCrosshair(v.weeks.map((_, i) => cx(i)));
  const hw = ch.sel !== null ? v.weeks[ch.sel] : undefined;
  const labelEvery = Math.ceil(n / 6);

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Kilómetros por semana, ${n} semanas. Flechas para recorrer.`}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        {ticks(0, v.yMax, 4).map((t) => (
          <g key={t}>
            <line x1={M.l} x2={width - M.r} y1={y(t)} y2={y(t)} stroke="var(--color-line)" />
            <text x={M.l - 6} y={y(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {t}
            </text>
          </g>
        ))}
        {v.weeks.map((w, i) => {
          const top = y(w.km);
          const h = Math.max(w.km > 0 ? 1 : 0, H - M.b - top);
          const sel = ch.sel === i;
          return (
            <g key={w.ws}>
              {w.current ? (
                <rect x={cx(i) - bw / 2 + 1} y={top + 1} width={bw - 2} height={Math.max(0, h - 1)} fill="var(--color-active)" fillOpacity={0.25} stroke="var(--color-active)" strokeWidth={2} />
              ) : (
                <rect x={cx(i) - bw / 2} y={top} width={bw} height={h} fill="var(--color-active)" opacity={ch.sel === null || sel ? 1 : 0.45} />
              )}
              <line x1={cx(i) - bw / 2 - 2} x2={cx(i) + bw / 2 + 2} y1={y(w.target)} y2={y(w.target)} stroke="var(--color-ink)" strokeWidth={2} />
              {!w.current && (
                <text x={cx(i)} y={Math.min(top, y(w.target)) - 5} textAnchor="middle" fontSize={9} fontWeight={700} fill={w.met ? 'var(--color-ok)' : 'var(--color-alert)'}>
                  {w.met ? '✔' : '✘'}
                </text>
              )}
              {(i % labelEvery === (n - 1) % labelEvery || w.current) && (
                <text x={cx(i)} y={H - 7} textAnchor="middle" fontSize={8} fill={w.current ? 'var(--color-ink)' : 'var(--color-dim)'}>
                  {w.current ? 'HOY' : short(w.ws)}
                </text>
              )}
            </g>
          );
        })}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {hw && ch.sel !== null && <Tip w={hw} x={(cx(ch.sel)) * k} width={width * k} />}
    </div>
  );
}

function Tip({ w, x, width }: { w: WeekBar; x: number; width: number }) {
  const left = x > width / 2;
  return (
    <div className="pointer-events-none absolute top-0 min-w-32 border border-line bg-void/95 px-2.5 py-2" style={left ? { right: width - x + 14 } : { left: x + 14 }} role="status">
      <p className="hud-label mb-1">
        {short(w.ws)} – {short(addDays(w.ws, 6))}
        {w.current ? ' · en curso' : ''}
      </p>
      <p className="text-sm font-bold tabular-nums text-ink">
        {dec(w.km)} <span className="text-[0.5625rem] font-normal text-dim">/ {num(w.target)} KM</span>
      </p>
      <p className="text-[0.625rem] tabular-nums text-dim">
        {w.runs} carrera{w.runs === 1 ? '' : 's'} · {int(w.kcal)} kcal
      </p>
      {!w.current && <p className={`mt-0.5 text-[0.625rem] font-bold uppercase ${w.met ? 'text-ok' : 'text-alert'}`}>{w.met ? '✔ Cumplida' : '✘ Fallada'}</p>}
    </div>
  );
}

function WeekTable({ weeks }: { weeks: readonly WeekBar[] }) {
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Km por semana y meta</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Semana</th>
            <th className="py-1 text-right font-normal">Km</th>
            <th className="py-1 text-right font-normal">Meta</th>
            <th className="py-1 text-right font-normal">Estado</th>
          </tr>
        </thead>
        <tbody>
          {[...weeks].reverse().map((w) => (
            <tr key={w.ws} className="border-t border-line">
              <td className="py-1.5 text-dim">{short(w.ws)}</td>
              <td className="py-1.5 text-right font-bold text-ink">{dec(w.km)}</td>
              <td className="py-1.5 text-right text-dim">{num(w.target)}</td>
              <td className={`py-1.5 text-right font-bold ${w.current ? 'text-active' : w.met ? 'text-ok' : 'text-alert'}`}>{w.current ? 'En curso' : w.met ? '✔' : '✘'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
