import { useId, useState } from 'react';
import { svgBox, useChartWidth, useUiScale } from '@/components/charts/scaled';
import { useCrosshair } from '@/components/charts/useCrosshair';
import { linear, niceMax, pathOf, ticks } from '@/core/chart/scale';
import { dec, int } from '@/core/format/number';
import { fmtDuration } from '@/core/run/format';
import { SAMPLE_CP, SAMPLE_FAST, type EvacSample } from './engine';

/**
 * Post-mortem de la persecución (C2 0.0.105): dos paneles con el mismo eje de tiempo (nunca dos escalas en uno).
 * Arriba la ventaja sobre la horda (franja roja: zona crítica bajo 50 m; rombos: puntos de control); abajo tu
 * velocidad contra la que hacía falta (línea roja punteada). Los frenesíes y la extracción caliente van rayados en los
 * dos. Tocá o arrastrá para ver cada muestra; «Tabla» las lista.
 */

const GAP_H = 112;
const SPEED_H = 78;
const SEP = 10;
const AXIS = 16;
const H = GAP_H + SEP + SPEED_H + AXIS;
const M = { l: 32, r: 10, t: 12 };
const CRITICAL_M = 50;

const at = (s: number) => fmtDuration(s * 1000);
const kmh = (x: EvacSample) => x[3] / 10;

/** Tramos seguidos con la horda acelerada: [desde, hasta] en segundos. */
function fastSpans(tr: readonly EvacSample[]): [number, number][] {
  const out: [number, number][] = [];
  let from: number | null = null;
  tr.forEach((x, i) => {
    const fast = (x[4] & SAMPLE_FAST) !== 0;
    if (fast && from === null) from = x[0];
    if ((!fast || i === tr.length - 1) && from !== null) {
      out.push([from, x[0]]);
      from = null;
    }
  });
  return out;
}

interface Props {
  trace: readonly EvacSample[];
  /** velocidad que hacía falta para no perder terreno (la de la horda, o más con carga pesada) */
  needKmh: number;
  outcome: 'EXTRACTED' | 'CAUGHT' | 'ABORTED';
}

export function PostMortem({ trace, needKmh, outcome }: Props) {
  const [table, setTable] = useState(false);
  const [ref, width, scale] = useChartWidth<HTMLDivElement>();
  const last = trace[trace.length - 1];
  if (!last || trace.length < 2 || last[0] <= 0) return null;
  const fast = fastSpans(trace);
  return (
    <section className="mt-3 border-t border-line pt-2" aria-label="Post-mortem de la persecución" data-evac-postmortem={trace.length}>
      <div className="flex items-center justify-between gap-2">
        <div className="min-w-0">
          <p className="text-[0.5625rem] font-bold uppercase tracking-[0.25em] text-dim">Post-mortem</p>
          <p className="text-[0.625rem] font-semibold uppercase leading-snug tracking-[0.1em] text-ink">
            Ventaja y velocidad en {at(last[0])}{fast.length ? ` · ${fast.length} ${fast.length === 1 ? 'tramo' : 'tramos'} con la horda acelerada` : ''}
          </p>
        </div>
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
        <SampleTable trace={trace} />
      ) : (
        <>
          <div ref={ref} className="relative mt-2" style={{ height: H * scale }}>
            {width > 0 && <Plot trace={trace} needKmh={needKmh} outcome={outcome} width={width} fast={fast} />}
          </div>
          <ul className="mt-1 flex flex-wrap gap-x-3 gap-y-1 text-[0.5625rem] uppercase tracking-[0.15em] text-dim">
            <li className="flex items-center gap-1.5">
              <span className="inline-block w-3 border-t-2 border-ink" aria-hidden /> Ventaja
            </li>
            <li className="flex items-center gap-1.5">
              <span className="inline-block w-3 border-t-2 border-active" aria-hidden /> Tu velocidad
            </li>
            <li className="flex items-center gap-1.5">
              <span className="inline-block w-3 border-t-2 border-dashed border-alert" aria-hidden /> Mínimo para no perder terreno
            </li>
            {fast.length > 0 && (
              <li className="flex items-center gap-1.5">
                <span className="inline-block size-2.5 bg-[repeating-linear-gradient(135deg,var(--color-alert)_0_1.5px,transparent_1.5px_4px)]" aria-hidden /> Horda acelerada
              </li>
            )}
          </ul>
        </>
      )}
    </section>
  );
}

function Plot({ trace, needKmh, outcome, width, fast }: Props & { width: number; fast: [number, number][] }) {
  const hatch = useId();
  const k = useUiScale();
  const T = trace[trace.length - 1]![0];
  const x = linear(0, T, M.l, width - M.r);
  const gMax = niceMax(Math.max(CRITICAL_M * 2, ...trace.map((s) => s[2])), 3);
  const yG = linear(0, gMax, GAP_H, M.t);
  const sTop = GAP_H + SEP;
  const vMax = niceMax(Math.max(needKmh * 1.3, ...trace.map(kmh)), 3);
  const yS = linear(0, vMax, sTop + SPEED_H, sTop + 8);
  const xs = trace.map((s) => x(s[0]));
  const ch = useCrosshair(xs);
  const sel = ch.sel !== null ? trace[ch.sel] : undefined;
  const sx = ch.sel !== null ? xs[ch.sel]! : 0;
  const gapPts = trace.map((s, i) => ({ x: xs[i]!, y: yG(s[2]) }));
  const spdPts = trace.map((s, i) => ({ x: xs[i]!, y: yS(kmh(s)) }));
  const end = gapPts[gapPts.length - 1]!;
  const bottom = sTop + SPEED_H;
  const xt = [0, T / 2, T];

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Post-mortem: ${trace.length} muestras en ${at(T)}. Arriba la ventaja sobre la horda, abajo tu velocidad. Flechas para recorrer.`}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        <defs>
          <pattern id={hatch} width="5" height="5" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
            <line x1="0" y1="0" x2="0" y2="5" stroke="var(--color-alert)" strokeWidth="1.5" strokeOpacity="0.45" />
          </pattern>
        </defs>
        {/* horda acelerada: rayado en los dos paneles */}
        {fast.map(([a, b]) => (
          <g key={a}>
            <rect x={x(a)} y={M.t} width={Math.max(2, x(b) - x(a))} height={GAP_H - M.t} fill={`url(#${hatch})`} />
            <rect x={x(a)} y={sTop} width={Math.max(2, x(b) - x(a))} height={SPEED_H} fill={`url(#${hatch})`} />
          </g>
        ))}
        {/* panel de la ventaja */}
        <rect x={M.l} y={yG(CRITICAL_M)} width={Math.max(0, width - M.l - M.r)} height={yG(0) - yG(CRITICAL_M)} fill="var(--color-alert)" fillOpacity={0.12} />
        {ticks(0, gMax, 3).map((t) => (
          <g key={`g${t}`}>
            <line x1={M.l} x2={width - M.r} y1={yG(t)} y2={yG(t)} stroke="var(--color-line)" />
            <text x={M.l - 5} y={yG(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {t}
            </text>
          </g>
        ))}
        <text x={M.l + 4} y={M.t - 3} fontSize={9} fill="var(--color-dim)" letterSpacing="0.08em">
          VENTAJA (M)
        </text>
        <text x={width - M.r - 4} y={yG(CRITICAL_M / 2) + 3} textAnchor="end" fontSize={8} fill="var(--color-dim)" letterSpacing="0.08em">
          CRÍTICO
        </text>
        <path d={pathOf(gapPts)} fill="none" stroke="var(--color-ink)" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
        {trace.map((s, i) =>
          s[4] & SAMPLE_CP ? (
            <rect
              key={`cp${s[0]}`}
              x={xs[i]! - 4}
              y={yG(s[2]) - 4}
              width={8}
              height={8}
              transform={`rotate(45 ${xs[i]!} ${yG(s[2])})`}
              fill="var(--color-active)"
              stroke="var(--color-panel)"
              strokeWidth={2}
            />
          ) : null,
        )}
        <circle cx={end.x} cy={end.y} r={4.5} fill={outcome === 'EXTRACTED' ? 'var(--color-ok)' : outcome === 'CAUGHT' ? 'var(--color-alert)' : 'var(--color-dim)'} stroke="var(--color-panel)" strokeWidth={2} />
        {/* panel de la velocidad */}
        {ticks(0, vMax, 2).map((t) => (
          <g key={`s${t}`}>
            <line x1={M.l} x2={width - M.r} y1={yS(t)} y2={yS(t)} stroke="var(--color-line)" />
            <text x={M.l - 5} y={yS(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {t}
            </text>
          </g>
        ))}
        <text x={M.l + 4} y={sTop + 4} fontSize={9} fill="var(--color-dim)" letterSpacing="0.08em">
          KM/H
        </text>
        <line x1={M.l} x2={width - M.r} y1={yS(needKmh)} y2={yS(needKmh)} stroke="var(--color-alert)" strokeWidth={1.5} strokeDasharray="5 3" />
        <path d={pathOf(spdPts)} fill="none" stroke="var(--color-active)" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
        {/* eje de tiempo */}
        {xt.map((t, i) => (
          <text key={i} x={x(t)} y={H - 3} textAnchor={i === 0 ? 'start' : i === 2 ? 'end' : 'middle'} fontSize={9} fill="var(--color-dim)">
            {at(Math.round(t))}
          </text>
        ))}
        {sel && (
          <g pointerEvents="none">
            <line x1={sx} x2={sx} y1={M.t} y2={bottom} stroke="var(--color-ink)" strokeWidth={1} strokeOpacity={0.6} />
            <circle cx={sx} cy={yG(sel[2])} r={4} fill="var(--color-ink)" stroke="var(--color-panel)" strokeWidth={2} />
            <circle cx={sx} cy={yS(kmh(sel))} r={4} fill="var(--color-active)" stroke="var(--color-panel)" strokeWidth={2} />
          </g>
        )}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={bottom} fill="transparent" {...ch.captureProps} />
      </svg>
      {sel && (
        <div
          className="pointer-events-none absolute top-0 min-w-32 border border-line bg-void/95 px-2.5 py-2"
          style={sx > width / 2 ? { right: (width - sx) * k + 10 } : { left: sx * k + 10 }}
          role="status"
          data-evac-tip
        >
          <p className="hud-label mb-1">{at(sel[0])}</p>
          <p className="text-xs font-bold tabular-nums text-ink">Ventaja {int(sel[2])} m</p>
          <p className="text-xs font-bold tabular-nums text-ink">Vos {dec(kmh(sel))} km/h</p>
          <p className="text-[0.625rem] uppercase tabular-nums text-dim">Recorrido {dec(sel[1] / 1000, 2)} km</p>
          {sel[4] & SAMPLE_FAST ? <p className="text-[0.625rem] font-bold uppercase text-alert">Horda acelerada</p> : null}
          {sel[4] & SAMPLE_CP ? <p className="text-[0.625rem] font-bold uppercase text-active">Punto de control</p> : null}
        </div>
      )}
    </div>
  );
}

function SampleTable({ trace }: { trace: readonly EvacSample[] }) {
  return (
    <div className="mt-2 max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Muestras de la persecución</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Tiempo</th>
            <th className="py-1 text-right font-normal">Km</th>
            <th className="py-1 text-right font-normal">Ventaja</th>
            <th className="py-1 text-right font-normal">Km/h</th>
          </tr>
        </thead>
        <tbody>
          {trace.map((s, i) => (
            <tr key={i} className="border-t border-line">
              <td className="py-1.5 text-dim">
                {at(s[0])}
                {s[4] & SAMPLE_CP ? <span className="ml-1 text-active">· control</span> : null}
                {s[4] & SAMPLE_FAST ? <span className="ml-1 text-alert">· acelerada</span> : null}
              </td>
              <td className="py-1.5 text-right text-ink">{dec(s[1] / 1000, 2)}</td>
              <td className={`py-1.5 text-right font-bold ${s[2] < CRITICAL_M ? 'text-alert' : 'text-ink'}`}>{int(s[2])} m</td>
              <td className="py-1.5 text-right text-ink">{dec(kmh(s))}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
