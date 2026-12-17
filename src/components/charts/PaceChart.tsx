import { useMemo, useState } from 'react';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { HudFrame } from '@/components/hud/HudFrame';
import { linear, pathOf } from '@/core/chart/scale';
import { paceSeries, paceTicks, ROLL_N, type PacePoint, type PaceRange } from '@/core/chart/paceSeries';
import { fmtPace } from '@/core/run/format';
import type { RunRecord } from '@/core/run/record';
import { dayKey, fmtDay } from '@/core/time/dates';
import { ChartHead } from './ChartHead';
import { LineKey } from './LineKey';
import { useCrosshair } from './useCrosshair';
import { dec } from '@/core/format/number';

const H = 184;
const M = { l: 38, r: 12, t: 18, b: 22 };
const RANGES = [
  { value: '90d', label: '90 días' },
  { value: 'all', label: 'Todo' },
] as const;
const shortDay = (k: string) => fmtDay(k).slice(0, 5);

/** Ritmo por carrera (puntos) + media móvil de 5 (línea). Arriba = más rápido. */
export function PaceChart({ runs, onOpen }: { runs: readonly RunRecord[]; onOpen: (id: string) => void }) {
  const [range, setRange] = useState<PaceRange>('90d');
  const [table, setTable] = useState(false);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const today = dayKey();
  const s = useMemo(() => paceSeries(runs, range, today), [runs, range, today]);
  const t = s.trend;
  const faster = t?.deltaS != null && t.deltaS <= -1;
  const slower = t?.deltaS != null && t.deltaS >= 1;

  return (
    <HudFrame label="Evolución de ritmo" accent={slower ? 'alert' : faster ? 'ok' : 'active'}>
      <ChartHead label="Ventana del gráfico" value={range} options={RANGES} onChange={setRange} table={table} onTable={setTable} />
      {t && (
        <p className="mb-2 text-xs uppercase tracking-[0.12em] text-dim">
          Media últimas {ROLL_N}: <span className="font-bold tabular-nums text-ink">{fmtPace(t.recentS)}/km</span>
          {t.deltaS !== null && (
            <span className={`ml-2 font-bold ${faster ? 'text-ok' : slower ? 'text-alert' : 'text-active'}`}>
              {faster ? '▼' : slower ? '▲' : '■'} {Math.abs(Math.round(t.deltaS))} s {faster ? 'más rápido' : slower ? 'más lento' : 'igual'}
            </span>
          )}
        </p>
      )}
      <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <LineKey kind="dot" /> Carrera
        </li>
        <li className="flex items-center gap-1.5">
          <LineKey kind="trend" /> Media {ROLL_N} carreras
        </li>
        <li className="ml-auto text-dim">▲ Arriba = más rápido</li>
      </ul>
      {s.points.length === 0 ? (
        <p className="py-6 text-center text-xs uppercase tracking-[0.12em] text-dim">Sin carreras de 1 km o más en la ventana.</p>
      ) : table ? (
        <PaceTable points={s.points} onOpen={onOpen} />
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot s={s} width={width} onOpen={onOpen} />}
        </div>
      )}
    </HudFrame>
  );
}

function Plot({ s, width, onOpen }: { s: ReturnType<typeof paceSeries>; width: number; onOpen: (id: string) => void }) {
  const k = useUiScale();
  const roll = s.rolling.length > 0;
  const right = roll ? 76 : M.r;
  const x = linear(0, s.span, M.l, width - right);
  const y = linear(s.yMin, s.yMax, M.t, H - M.b); // yMin (más rápido) arriba
  const pts = s.points.map((p) => ({ x: x(p.i), y: y(p.paceS) }));
  const line = s.rolling.map((p) => ({ x: x(p.i), y: y(p.paceS) }));
  const ch = useCrosshair(pts.map((p) => p.x));
  const hp = ch.sel !== null ? s.points[ch.sel] : undefined;
  const hxy = ch.sel !== null ? pts[ch.sel] : undefined;
  const bestXY = s.best ? { x: x(s.best.i), y: y(s.best.paceS) } : null;
  const lastRoll = s.rolling[s.rolling.length - 1];
  const lastRollXY = line[line.length - 1];

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Ritmo por carrera del ${fmtDay(s.from)} al ${fmtDay(s.to)}. Flechas para recorrer.`}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        {paceTicks(s.yMin, s.yMax).map((v) => (
          <g key={v}>
            <line x1={M.l} x2={width - right} y1={y(v)} y2={y(v)} stroke="var(--color-line)" />
            <text x={M.l - 6} y={y(v) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {fmtPace(v)}
            </text>
          </g>
        ))}
        <text x={M.l} y={H - 6} fontSize={9} fill="var(--color-dim)">
          {shortDay(s.from)}
        </text>
        <text x={width - right} y={H - 6} fontSize={9} textAnchor="end" fill="var(--color-dim)">
          {shortDay(s.to)}
        </text>
        {line.length > 1 && <path d={pathOf(line)} fill="none" stroke="var(--color-ink)" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />}
        {pts.map((p, i) => (
          <circle key={s.points[i]!.id} cx={p.x} cy={p.y} r={4} fill="var(--color-active)" stroke="var(--color-panel)" strokeWidth={2} />
        ))}
        {bestXY && s.best && (
          <g pointerEvents="none">
            <circle cx={bestXY.x} cy={bestXY.y} r={7} fill="none" stroke="var(--color-ok)" strokeWidth={2} />
            {ch.sel === null && (
              <text
                x={bestXY.x > width / 2 ? bestXY.x - 10 : bestXY.x + 10}
                y={Math.max(M.t + 4, bestXY.y - 8)}
                textAnchor={bestXY.x > width / 2 ? 'end' : 'start'}
                fontSize={9}
                fontWeight={700}
                fill="var(--color-ink)"
                paintOrder="stroke"
                stroke="var(--color-panel)"
                strokeWidth={3}
              >
                MEJOR {fmtPace(s.best.paceS)}
              </text>
            )}
          </g>
        )}
        {lastRoll && lastRollXY && (
          <text x={width - right + 8} y={Math.min(H - M.b, Math.max(M.t + 6, lastRollXY.y + 3))} fontSize={9} fill="var(--color-ink)" letterSpacing="0.05em">
            MEDIA {fmtPace(lastRoll.paceS)}
          </text>
        )}
        {hp && hxy && (
          <g pointerEvents="none">
            <line x1={hxy.x} x2={hxy.x} y1={M.t} y2={H - M.b} stroke="var(--color-ink)" strokeOpacity={0.45} />
            <circle cx={hxy.x} cy={hxy.y} r={5} fill="var(--color-active)" stroke="var(--color-ink)" strokeWidth={2} />
          </g>
        )}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - right)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {hp && hxy && <Tip p={hp} x={hxy.x * k} width={width * k} onOpen={onOpen} />}
    </div>
  );
}

function Tip({ p, x, width, onOpen }: { p: PacePoint; x: number; width: number; onOpen: (id: string) => void }) {
  const left = x > width / 2;
  return (
    <div className="absolute top-0 min-w-28 border border-line bg-void/95 px-2.5 py-2" style={left ? { right: width - x + 10 } : { left: x + 10 }} role="status">
      <p className="hud-label mb-1">{fmtDay(p.day)}</p>
      <p className="text-sm font-bold tabular-nums text-ink">
        {fmtPace(p.paceS)}
        <span className="ml-1 text-[0.5625rem] font-normal text-dim">/KM</span>
      </p>
      <p className="text-[0.625rem] tabular-nums text-dim">{dec(p.km, 2)} km</p>
      <button type="button" onPointerDown={(e) => e.stopPropagation()} onClick={() => onOpen(p.id)} className="mt-1 text-[0.5625rem] font-bold uppercase tracking-[0.15em] text-active">
        Ver carrera ›
      </button>
    </div>
  );
}

function PaceTable({ points, onOpen }: { points: readonly PacePoint[]; onOpen: (id: string) => void }) {
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Ritmo por carrera</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Fecha</th>
            <th className="py-1 text-right font-normal">Km</th>
            <th className="py-1 text-right font-normal">Ritmo</th>
          </tr>
        </thead>
        <tbody>
          {[...points].reverse().map((p) => (
            <tr key={p.id} className="border-t border-line" onClick={() => onOpen(p.id)}>
              <td className="py-1.5 text-dim">{fmtDay(p.day)}</td>
              <td className="py-1.5 text-right text-ink">{dec(p.km, 2)}</td>
              <td className="py-1.5 text-right font-bold text-ink">{fmtPace(p.paceS)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
