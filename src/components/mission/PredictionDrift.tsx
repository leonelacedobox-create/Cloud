import { useMemo } from 'react';
import { svgBox, useChartWidth, useUiScale } from '@/components/charts/scaled';
import { useCrosshair } from '@/components/charts/useCrosshair';
import { linear, pathOf } from '@/core/chart/scale';
import { predictionDrift, predictionHistory } from '@/core/mission/predict';
import { fmtDay, type DayKey } from '@/core/time/dates';

const H = 84;
const M = { l: 34, r: 8, t: 8, b: 14 };
const DAYS = 14;
/** Recorte visual: un día atípico (+200 d) no aplasta al resto; el tooltip da el valor real. */
const CLAMP = 45;
const clampV = (v: number) => Math.max(-CLAMP, Math.min(CLAMP, v));
const short = (k: string) => fmtDay(k).slice(0, 5);
const vsTxt = (v: number) => (v > 0 ? `${v} d tarde` : v < 0 ? `${-v} d antes` : 'en el límite');

interface Props {
  weights: readonly { date: DayKey; kg: number }[];
  targetKg: number;
  deadline: DayKey;
  today: DayKey;
}

/** Cómo se movió la fecha predicha en los últimos 14 días (0 = límite; abajo = antes). */
export function PredictionDrift({ weights, targetKg, deadline, today }: Props) {
  const h = useMemo(() => predictionHistory(weights, targetKg, deadline, today, DAYS), [weights, targetKg, deadline, today]);
  const drift = predictionDrift(h);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const vals = h.map((p) => p.vsDeadline).filter((v): v is number => v !== null);
  if (vals.length < 2) return null;
  const better = drift !== null && drift.days < 0;
  const worse = drift !== null && drift.days > 0;

  return (
    <div className="mt-3 border-t border-line pt-3">
      <p className="hud-label mb-1">Fecha predicha · últimos {DAYS} días</p>
      {drift && (
        <p className={`mb-1 text-[0.6875rem] font-bold uppercase tracking-[0.1em] ${better ? 'text-ok' : worse ? 'text-alert' : 'text-active'}`}>
          {better ? '▼ Se adelantó' : worse ? '▲ Se atrasó' : '■ Sin cambios'} {drift.days !== 0 && `${Math.abs(drift.days)} día${Math.abs(drift.days) === 1 ? '' : 's'}`}
          <span className="font-normal text-dim"> desde el {short(drift.from.day)}</span>
        </p>
      )}
      <div ref={ref} className="relative" style={{ height: H * k }}>
        {width > 0 && <Spark h={h} vals={vals} width={width} />}
      </div>
    </div>
  );
}

function Spark({ h, vals, width }: { h: ReturnType<typeof predictionHistory>; vals: number[]; width: number }) {
  const k = useUiScale();
  const lo = Math.min(-5, ...vals.map(clampV));
  const hi = Math.max(5, ...vals.map(clampV));
  const pad = Math.max(2, (hi - lo) * 0.12);
  const x = linear(0, h.length - 1, M.l, width - M.r);
  const y = linear(lo - pad, hi + pad, M.t, H - M.b); // + tarde abajo, − antes arriba
  const zero = y(0);
  const pts = h.map((p, i) => (p.vsDeadline === null ? null : { x: x(i), y: y(clampV(p.vsDeadline)), i }));
  // tramos continuos (los días sin fecha cortan la línea)
  const runs: { x: number; y: number }[][] = [];
  let cur: { x: number; y: number }[] = [];
  for (const p of pts) {
    if (p) cur.push(p);
    else if (cur.length) (runs.push(cur), (cur = []));
  }
  if (cur.length) runs.push(cur);
  const ch = useCrosshair(h.map((_, i) => x(i)));
  const sp = ch.sel !== null ? h[ch.sel] : undefined;
  const last = [...pts].reverse().find((p) => p !== null);

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label="Días antes o después del límite según la predicción de cada día. Flechas para recorrer."
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        <rect x={M.l} y={M.t} width={width - M.l - M.r} height={Math.max(0, zero - M.t)} fill="var(--color-ok)" opacity={0.06} />
        <rect x={M.l} y={zero} width={width - M.l - M.r} height={Math.max(0, H - M.b - zero)} fill="var(--color-alert)" opacity={0.06} />
        <line x1={M.l} x2={width - M.r} y1={zero} y2={zero} stroke="var(--color-ink)" strokeWidth={1} />
        <text x={M.l - 5} y={zero + 3} textAnchor="end" fontSize={8} fill="var(--color-dim)">
          LÍM
        </text>
        <text x={M.l - 5} y={M.t + 6} textAnchor="end" fontSize={8} fill="var(--color-dim)">
          ANTES
        </text>
        <text x={M.l - 5} y={H - M.b} textAnchor="end" fontSize={8} fill="var(--color-dim)">
          TARDE
        </text>
        {runs.map((r, k) => (
          <path key={k} d={pathOf(r)} fill="none" stroke="var(--color-active)" strokeWidth={2} strokeLinejoin="round" />
        ))}
        {pts.map((p) => p && <circle key={p.i} cx={p.x} cy={p.y} r={p === last ? 4 : 2.5} fill="var(--color-active)" stroke="var(--color-panel)" strokeWidth={p === last ? 2 : 1} />)}
        {h.map((p, i) => p.vsDeadline === null && <text key={p.day} x={x(i)} y={zero + 3} textAnchor="middle" fontSize={8} fill="var(--color-mute)">✕</text>)}
        <text x={M.l} y={H - 3} fontSize={8} fill="var(--color-dim)">
          {short(h[0]!.day)}
        </text>
        <text x={width - M.r} y={H - 3} textAnchor="end" fontSize={8} fill="var(--color-ink)">
          HOY
        </text>
        {ch.sel !== null && <line x1={x(ch.sel)} x2={x(ch.sel)} y1={M.t} y2={H - M.b} stroke="var(--color-ink)" strokeOpacity={0.45} pointerEvents="none" />}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {sp && (
        <p role="status" className="pointer-events-none absolute right-0 top-0 border border-line bg-void/95 px-2 py-1 text-[0.625rem] uppercase tracking-[0.1em] text-ink">
          {short(sp.day)} · {sp.vsDeadline === null ? (sp.kind === 'stalled' ? 'estancado' : 'sin datos') : vsTxt(sp.vsDeadline)}
        </p>
      )}
    </div>
  );
}
