import { useMemo, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { linear, niceMax, ticks } from '@/core/chart/scale';
import type { TrackPoint } from '@/core/run/engine';
import { groupMinutes, kcalPerMinute, kcalStats, type KcalBar } from '@/core/run/kcalMinutes';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { useCrosshair } from './useCrosshair';
import { dec } from '@/core/format/number';

const H = 140;
const M = { l: 28, r: 6, t: 12, b: 20 };
const GAP = 2;

const minLabel = (b: KcalBar) => (b.mins === 1 ? `Min ${b.from + 1}` : `Min ${b.from + 1}–${b.from + b.mins}`);

/** Kcal de cada minuto de la carrera: dónde quemaste y dónde aflojaste. */
export function KcalMinuteChart({ points, kg, activeMs }: { points: readonly TrackPoint[]; kg: number; activeMs: number }) {
  const per = useMemo(() => kcalPerMinute(points, kg), [points, kg]);
  const stats = kcalStats(per, activeMs);
  const g = useMemo(() => groupMinutes(per), [per]);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const [table, setTable] = useState(false);
  if (!stats || per.length < 2) return null;
  const avgBar = stats.avg * g.size;
  // El último minuto casi siempre queda cortado: no es «aflojar».
  const partialLast = per.length > Math.floor(activeMs / 60_000);

  return (
    <HudFrame label={`Kcal por ${g.size === 1 ? 'minuto' : `${g.size} min`}`} accent="ok">
      <div className="mb-2 flex items-start justify-between gap-2">
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim" data-kcalmin>
          Prom. <span className="font-bold tabular-nums text-ink">{dec(stats.avg)}</span> kcal/min · pico{' '}
          <span className="font-bold tabular-nums text-ok">{dec(stats.peakKcal)}</span> en el min {stats.peakMin + 1}
        </p>
        <button
          type="button"
          aria-pressed={table}
          onClick={() => setTable(!table)}
          className={`min-h-11 shrink-0 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${table ? 'border-ink text-ink' : 'border-line text-dim'}`}
        >
          {table ? 'Gráfico' : 'Tabla'}
        </button>
      </div>
      {table ? (
        <BarTable bars={g.bars} />
      ) : (
        <>
          <div ref={ref} className="relative" style={{ height: H * k }}>
            {width > 0 && <Plot bars={g.bars} avg={avgBar} width={width} partialLast={partialLast} />}
          </div>
          <p className="mt-1 text-[0.5625rem] uppercase leading-relaxed tracking-[0.15em] text-dim">
            <span className="mr-1 inline-block w-3 border-t border-dashed border-ink align-middle" aria-hidden /> Promedio · en rojo, tramos 30 % bajo el promedio
          </p>
        </>
      )}
    </HudFrame>
  );
}

function Plot({ bars, avg, width, partialLast }: { bars: readonly KcalBar[]; avg: number; width: number; partialLast: boolean }) {
  const k = useUiScale();
  const n = bars.length;
  const max = Math.max(avg, ...bars.map((b) => b.kcal));
  const yMax = niceMax(max * 1.05, 3);
  const slot = (width - M.l - M.r) / Math.max(1, n);
  const bw = Math.max(1, Math.min(18, slot - GAP));
  const cx = (i: number) => M.l + slot * i + slot / 2;
  const y = linear(0, yMax, H - M.b, M.t);
  const ch = useCrosshair(bars.map((_, i) => cx(i)));
  const hb = ch.sel !== null ? bars[ch.sel] : undefined;
  const labelEvery = Math.ceil(n / 6);
  const partial = (i: number) => partialLast && i === n - 1;
  const low = (i: number) => !partial(i) && bars[i]!.kcal < avg * 0.7;

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Kcal por tramo, ${n} barras. Flechas para recorrer.`}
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
        {bars.map((b, i) => {
          const top = y(b.kcal);
          const h = Math.max(b.kcal > 0 ? 1 : 0, H - M.b - top);
          return (
            <rect
              key={b.from}
              x={cx(i) - bw / 2}
              y={top}
              width={bw}
              height={h}
              rx={Math.min(2, bw / 4)}
              fill={partial(i) ? 'var(--color-dim)' : low(i) ? 'var(--color-alert)' : 'var(--color-ok)'}
              opacity={ch.sel === null || ch.sel === i ? 1 : 0.45}
            />
          );
        })}
        <line x1={M.l} x2={width - M.r} y1={y(avg)} y2={y(avg)} stroke="var(--color-ink)" strokeWidth={1} strokeDasharray="4 3" />
        {bars.map((b, i) =>
          i % labelEvery === 0 ? (
            <text key={b.from} x={cx(i)} y={H - 6} textAnchor="middle" fontSize={8} fill="var(--color-dim)">
              {b.from + 1}
            </text>
          ) : null,
        )}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {hb && ch.sel !== null && (
        <div
          className="pointer-events-none absolute top-0 min-w-28 border border-line bg-void/95 px-2.5 py-2"
          style={cx(ch.sel) > width / 2 ? { right: (width - cx(ch.sel)) * k + 12 } : { left: cx(ch.sel) * k + 12 }}
          role="status"
        >
          <p className="hud-label mb-1">{minLabel(hb)}</p>
          <p className="text-sm font-bold tabular-nums text-ink">
            {dec(hb.kcal)} <span className="text-[0.5625rem] font-normal text-dim">KCAL</span>
          </p>
          {partial(ch.sel) ? <p className="text-[0.625rem] uppercase text-dim">Minuto parcial</p> : low(ch.sel) && <p className="text-[0.625rem] font-bold uppercase text-alert">Aflojaste</p>}
        </div>
      )}
    </div>
  );
}

function BarTable({ bars }: { bars: readonly KcalBar[] }) {
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Kcal por tramo de la carrera</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Tramo</th>
            <th className="py-1 text-right font-normal">Kcal</th>
          </tr>
        </thead>
        <tbody>
          {bars.map((b) => (
            <tr key={b.from} className="border-t border-line">
              <td className="py-1.5 text-dim">{minLabel(b)}</td>
              <td className="py-1.5 text-right font-bold text-ink">{dec(b.kcal)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
