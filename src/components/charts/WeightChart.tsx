import { useMemo, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { localPoint, svgBox, useChartWidth, useUiScale } from './scaled';
import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { linear, nearestIndex, pathOf, ticks } from '@/core/chart/scale';
import { deviationOn, forecastOf, idealOn, weightSeries, type ChartRange, type Forecast, type SeriesPoint } from '@/core/chart/weightSeries';
import { predictArrival } from '@/core/mission/predict';
import type { TrajectoryInput } from '@/core/mission/trajectory';
import { dayKey, fmtDay } from '@/core/time/dates';
import { LineKey } from './LineKey';
import { dec } from '@/core/format/number';

const H = 184;
const M = { l: 34, r: 10, t: 16, b: 22 };
/** Separación mínima (px) entre puntos para dibujar todos los marcadores sin que se pisen. */
const MARKER_GAP = 11;
const RANGES = [
  { value: 'mission', label: 'Misión' },
  { value: 'recent', label: '30 días' },
] as const;

const kgTxt = (v: number) => dec(v);
const devTxt = (d: number) => {
  const r = Math.round(d * 10) / 10;
  return `${r > 0 ? '+' : r < 0 ? '−' : '±'}${dec(Math.abs(r))} kg`;
};
const shortDay = (k: string) => fmtDay(k).slice(0, 5);

interface Props {
  plan: TrajectoryInput;
  weights: readonly { date: string; kg: number }[];
}

/** Curva de peso: real (sólida, ámbar) vs. proyección ideal (punteada) y meta. */
export function WeightChart({ plan, weights }: Props) {
  const [range, setRange] = useState<ChartRange>('mission');
  const [table, setTable] = useState(false);
  const [sel, setSel] = useState<number | null>(null);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const today = dayKey();
  const s = useMemo(() => weightSeries(plan, weights, range, today), [plan, weights, range, today]);
  const fc = useMemo(() => {
    const p = predictArrival(weights, plan.targetWeight, plan.deadline, today);
    return p.kind === 'eta' ? forecastOf(s, today, p.smoothKg, p.rateKgWeek / 7, p.date) : null;
  }, [s, weights, plan.targetWeight, plan.deadline, today]);

  const pick = (r: ChartRange) => {
    setRange(r);
    setSel(null);
  };

  return (
    <HudFrame label="Curva de peso" accent="active">
      <div className="mb-3 flex items-center justify-between gap-2">
        <Segmented label="Ventana del gráfico" value={range} options={RANGES} onChange={pick} />
        <button
          type="button"
          aria-pressed={table}
          onClick={() => setTable((t) => !t)}
          className={`min-h-11 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${table ? 'border-ink text-ink' : 'border-line text-dim'}`}
        >
          {table ? 'Gráfico' : 'Tabla'}
        </button>
      </div>
      <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <LineKey kind="real" /> Peso real
        </li>
        <li className="flex items-center gap-1.5">
          <LineKey kind="ideal" /> Proyección ideal
        </li>
        {s.showTarget && (
          <li className="flex items-center gap-1.5">
            <LineKey kind="target" /> Meta
          </li>
        )}
        {fc && (
          <li className="flex items-center gap-1.5">
            <LineKey kind="forecast" /> Proyección 7 días
          </li>
        )}
      </ul>
      {table ? (
        <SeriesTable plan={plan} points={s.real} />
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot plan={plan} s={s} fc={fc} width={width} sel={sel} setSel={setSel} />}
        </div>
      )}
      {s.real.length === 0 && <p className="mt-2 text-xs uppercase tracking-[0.12em] text-dim">Sin pesajes en esta ventana.</p>}
    </HudFrame>
  );
}

interface PlotProps {
  plan: TrajectoryInput;
  s: ReturnType<typeof weightSeries>;
  fc: Forecast | null;
  width: number;
  sel: number | null;
  setSel: (i: number | null) => void;
}

/** Separa dos etiquetas verticales al menos `gap` px manteniendo su orden. */
/** true si los puntos están lo bastante separados como para marcar cada uno. */
function sparse(pts: readonly { x: number }[]): boolean {
  for (let k = 1; k < pts.length; k++) if (pts[k]!.x - pts[k - 1]!.x < MARKER_GAP) return false;
  return true;
}

function spread(a: number, b: number, gap: number): [number, number] {
  if (Math.abs(a - b) >= gap) return [a, b];
  const mid = (a + b) / 2;
  const up = a <= b;
  return [mid + (up ? -gap / 2 : gap / 2), mid + (up ? gap / 2 : -gap / 2)];
}

function Plot({ plan, s, fc, width, sel, setSel }: PlotProps) {
  const k = useUiScale();
  // Si la serie termina en el borde derecho, las etiquetas van en un margen propio.
  const edge = s.todayI === null;
  const right = edge ? 72 : M.r;
  const x = linear(0, s.span, M.l, width - right);
  const y = linear(s.yMin, s.yMax, H - M.b, M.t);
  const yt = ticks(s.yMin, s.yMax, 4);
  const real = s.real.map((p) => ({ x: x(p.i), y: y(p.kg) }));
  const ideal = s.ideal.map((p) => ({ x: x(p.i), y: y(p.kg) }));
  const xs = real.map((p) => p.x);
  const last = s.real[s.real.length - 1];
  const lastXY = real[real.length - 1];

  // Etiquetas directas: real en su último punto, ideal en el mismo día.
  let labels: { x: number; y: number; text: string; anchor: 'start' | 'end'; real: boolean }[] = [];
  if (last && lastXY) {
    const idealKg = idealOn(plan, last.day);
    const iy = y(idealKg);
    let ry: number;
    let ly: number;
    let lx: number;
    let anchor: 'start' | 'end' = 'start';
    if (edge) {
      lx = width - right + 8;
      [ry, ly] = spread(lastXY.y + 3, iy + 3, 12);
    } else {
      const above = lastXY.y <= iy; // real más arriba en pantalla = más liviano
      anchor = lastXY.x > width - 90 ? 'end' : 'start';
      lx = lastXY.x + (anchor === 'end' ? -8 : 8);
      [ry, ly] = spread(lastXY.y + (above ? -8 : 14), iy + (above ? 14 : -8), 12);
    }
    labels = [
      { x: lx, y: ry, text: `REAL ${kgTxt(last.kg)}`, anchor, real: true },
      { x: lx, y: ly, text: `IDEAL ${kgTxt(idealKg)}`, anchor, real: false },
    ].map((l) => ({ ...l, y: Math.min(H - M.b - 2, Math.max(M.t + 8, l.y)) }));
  }

  const choose = (px: number) => {
    const i = nearestIndex(xs, px);
    setSel(i < 0 ? null : i);
  };
  const onMove = (e: PointerEvent<SVGRectElement>) => {
    const pt = localPoint(e, k);
    if (pt) choose(pt.x);
  };
  const onKey = (e: KeyboardEvent<SVGSVGElement>) => {
    if (!xs.length) return;
    const cur = sel ?? xs.length - 1;
    const next =
      e.key === 'ArrowLeft' ? cur - 1 : e.key === 'ArrowRight' ? cur + 1 : e.key === 'Home' ? 0 : e.key === 'End' ? xs.length - 1 : null;
    if (e.key === 'Escape') setSel(null);
    if (next === null) return;
    e.preventDefault();
    setSel(Math.min(xs.length - 1, Math.max(0, next)));
  };

  const hp = sel !== null ? s.real[sel] : undefined;
  const hxy = sel !== null ? real[sel] : undefined;
  const tY = s.showTarget ? y(s.target) : null;

  return (
    <>
      <svg
        {...svgBox(width, H, k)}
        tabIndex={0}
        role="group"
        aria-label={`Curva de peso del ${fmtDay(s.from)} al ${fmtDay(s.to)}. Flechas para recorrer pesajes.`}
        onKeyDown={onKey}
        onFocus={() => sel === null && xs.length && setSel(xs.length - 1)}
        onBlur={() => setSel(null)}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
      >
        {/* grilla y eje Y */}
        {yt.map((v) => (
          <g key={v}>
            <line x1={M.l} x2={width - right} y1={y(v)} y2={y(v)} stroke="var(--color-line)" strokeWidth={1} />
            <text x={M.l - 6} y={y(v) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {v % 1 ? dec(v) : v}
            </text>
          </g>
        ))}
        {/* eje X: extremos */}
        <text x={M.l} y={H - 6} fontSize={9} fill="var(--color-dim)">
          {shortDay(s.from)}
        </text>
        <text x={width - right} y={H - 6} fontSize={9} textAnchor="end" fill="var(--color-dim)">
          {shortDay(s.to)}
        </text>
        {/* hoy */}
        {s.todayI !== null && (
          <g>
            <line x1={x(s.todayI)} x2={x(s.todayI)} y1={M.t - 4} y2={H - M.b} stroke="var(--color-mute)" strokeDasharray="2 3" />
            <text x={x(s.todayI)} y={M.t - 6} fontSize={8} textAnchor="middle" fill="var(--color-dim)" letterSpacing="0.15em">
              HOY
            </text>
          </g>
        )}
        {/* meta */}
        {tY !== null && (
          <g>
            <line x1={M.l} x2={width - right} y1={tY} y2={tY} stroke="var(--color-ok)" strokeWidth={1} opacity={0.75} />
            <text x={M.l + 4} y={tY - 4} fontSize={9} fill="var(--color-dim)" letterSpacing="0.1em">
              META {kgTxt(s.target)}
            </text>
          </g>
        )}
        {/* proyección ideal */}
        <path d={pathOf(ideal)} fill="none" stroke="var(--color-dim)" strokeWidth={2} strokeDasharray="6 4" />
        {/* proyección del ritmo de 7 días */}
        {fc && (
          <g pointerEvents="none">
            <path d={pathOf(fc.points.map((p) => ({ x: x(p.i), y: y(p.kg) })))} fill="none" stroke="var(--color-active)" strokeWidth={2} strokeDasharray="2 3" />
            <circle cx={x(fc.points[1].i)} cy={y(fc.points[1].kg)} r={4} fill="var(--color-panel)" stroke={fc.arrives ? 'var(--color-ok)' : 'var(--color-alert)'} strokeWidth={2} />
            {sel === null && (
              <text
                x={x(fc.points[1].i) - 7}
                y={y(fc.points[1].kg) + (fc.arrives ? -8 : 14)}
                textAnchor="end"
                fontSize={9}
                fontWeight={700}
                fill="var(--color-ink)"
                paintOrder="stroke"
                stroke="var(--color-panel)"
                strokeWidth={3}
              >
                {fc.arrives ? `LLEGADA ${shortDay(fc.points[1].day)}` : `AL LÍMITE ${kgTxt(fc.points[1].kg)}`}
              </text>
            )}
          </g>
        )}
        {/* peso real */}
        {real.length > 1 && (
          <path d={pathOf(real)} fill="none" stroke="var(--color-active)" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
        )}
        {(sparse(real) ? real : real.slice(-1)).map((p, i) => (
          <circle key={i} cx={p.x} cy={p.y} r={4} fill="var(--color-active)" stroke="var(--color-panel)" strokeWidth={2} />
        ))}
        {/* etiquetas directas */}
        {sel === null &&
          labels.map((l) => (
            <text
              key={l.text}
              x={l.x}
              y={l.y}
              fontSize={9}
              fontWeight={l.real ? 700 : 400}
              textAnchor={l.anchor}
              fill={l.real ? 'var(--color-ink)' : 'var(--color-dim)'}
              letterSpacing="0.05em"
              paintOrder="stroke"
              stroke="var(--color-panel)"
              strokeWidth={3}
            >
              {l.text}
            </text>
          ))}
        {/* crosshair */}
        {hp && hxy && (
          <g pointerEvents="none">
            <line x1={hxy.x} x2={hxy.x} y1={M.t} y2={H - M.b} stroke="var(--color-ink)" strokeOpacity={0.45} />
            <circle cx={hxy.x} cy={y(idealOn(plan, hp.day))} r={3} fill="var(--color-dim)" stroke="var(--color-panel)" strokeWidth={2} />
            <circle cx={hxy.x} cy={hxy.y} r={5} fill="var(--color-active)" stroke="var(--color-ink)" strokeWidth={2} />
          </g>
        )}
        {/* capa de captura: el puntero solo busca la X */}
        <rect
          x={M.l}
          y={0}
          width={Math.max(0, width - M.l - right)}
          height={H - M.b}
          fill="transparent"
          onPointerDown={onMove}
          onPointerMove={onMove}
          onPointerLeave={(e) => e.pointerType === 'mouse' && setSel(null)}
        />
      </svg>
      {hp && hxy && <Tooltip plan={plan} p={hp} x={hxy.x * k} width={width * k} />}
    </>
  );
}

function Tooltip({ plan, p, x, width }: { plan: TrajectoryInput; p: SeriesPoint; x: number; width: number }) {
  const dev = deviationOn(plan, p);
  const left = x > width / 2;
  const behind = dev > 0.05;
  const ahead = dev < -0.05;
  return (
    <div
      role="status"
      className="pointer-events-none absolute top-0 min-w-32 border border-line bg-void/95 px-2.5 py-2"
      style={left ? { right: width - x + 10 } : { left: x + 10 }}
    >
      <p className="hud-label mb-1">{fmtDay(p.day)}</p>
      <p className="flex items-center gap-2">
        <LineKey kind="real" width={12} />
        <span className="text-sm font-bold tabular-nums text-ink">{kgTxt(p.kg)}</span>
        <span className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Real</span>
      </p>
      <p className="flex items-center gap-2">
        <LineKey kind="ideal" width={12} />
        <span className="text-sm font-bold tabular-nums text-ink">{kgTxt(idealOn(plan, p.day))}</span>
        <span className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Ideal</span>
      </p>
      <p className={`mt-1 text-[0.625rem] font-bold uppercase tracking-[0.1em] ${behind ? 'text-alert' : ahead ? 'text-ok' : 'text-active'}`}>
        {behind ? '▲' : ahead ? '▼' : '■'} {devTxt(dev)} {behind ? 'atrasado' : ahead ? 'adelantado' : 'en curva'}
      </p>
    </div>
  );
}

function SeriesTable({ plan, points }: { plan: TrajectoryInput; points: readonly SeriesPoint[] }) {
  const rows = [...points].reverse();
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Pesajes de la ventana: real, ideal y desvío</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Fecha</th>
            <th className="py-1 text-right font-normal">Real</th>
            <th className="py-1 text-right font-normal">Ideal</th>
            <th className="py-1 text-right font-normal">Desvío</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((p) => {
            const d = deviationOn(plan, p);
            return (
              <tr key={p.day} className="border-t border-line">
                <td className="py-1.5 text-dim">{fmtDay(p.day)}</td>
                <td className="py-1.5 text-right font-bold text-ink">{kgTxt(p.kg)}</td>
                <td className="py-1.5 text-right text-dim">{kgTxt(idealOn(plan, p.day))}</td>
                <td className={`py-1.5 text-right font-bold ${d > 0.05 ? 'text-alert' : d < -0.05 ? 'text-ok' : 'text-active'}`}>
                  {d > 0.05 ? '▲ ' : d < -0.05 ? '▼ ' : ''}
                  {devTxt(d)}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
