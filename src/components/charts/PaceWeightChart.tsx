import { useId, useMemo, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { localPoint, svgBox, useChartWidth, useUiScale } from './scaled';
import { HudFrame } from '@/components/hud/HudFrame';
import { paceTicks } from '@/core/chart/paceSeries';
import { paceWeight, PW_MIN_M, type PWPoint, type PWVerdict } from '@/core/chart/paceWeight';
import { linear, ticks } from '@/core/chart/scale';
import { fmtPace } from '@/core/run/format';
import type { RunRecord } from '@/core/run/record';
import { fmtDay } from '@/core/time/dates';
import { LineKey } from './LineKey';
import { useKeepOnBlur } from './useCrosshair';

const H = 200;
const M = { l: 38, r: 14, t: 14, b: 30 };
/** Radio de captura del toque (px): más grande que el punto. */
const HIT = 36;

function Summary({ v }: { v: PWVerdict }) {
  if (v.kind === 'insufficient')
    return <p className="mb-2 text-[0.6875rem] uppercase tracking-[0.12em] text-dim">Faltan {v.need} para medir la relación.</p>;
  if (v.kind === 'weak')
    return (
      <p className="mb-2 text-[0.6875rem] uppercase tracking-[0.12em] text-dim">
        Sin relación clara todavía <span className="text-mute">(r = {v.fit.r.toFixed(2)})</span>
      </p>
    );
  if (v.kind === 'slower')
    return (
      <p className="mb-2 text-[0.6875rem] uppercase leading-relaxed tracking-[0.12em] text-alert">
        ▲ Más liviano, más lento: +{v.sPerKg.toFixed(1)} s/km por kg. Señal de déficit excesivo o fatiga: revisá sueño y proteína.
      </p>
    );
  return (
    <p className="mb-2 text-[0.6875rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
      Cada kg menos ≈ <span className="font-bold text-ok">{v.sPerKg.toFixed(1)} s/km más rápido</span>
      {v.atTarget !== null && (
        <>
          {' '}
          · En la meta: <span className="font-bold tabular-nums text-ink">{fmtPace(v.atTarget)}/km</span>
        </>
      )}
      <span className="block text-[0.5625rem] text-mute">r = {v.fit.r.toFixed(2)} · n = {v.fit.n} · correlación: entrenar también te hace más rápido</span>
    </p>
  );
}

/** Dispersión ritmo (Y, arriba = más rápido) vs peso corporal del día de la carrera (X). */
export function PaceWeightChart({ runs, targetKg, onOpen }: { runs: readonly RunRecord[]; targetKg: number; onOpen: (id: string) => void }) {
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const [table, setTable] = useState(false);
  const pw = useMemo(() => paceWeight(runs, targetKg), [runs, targetKg]);
  const v = pw.verdict;

  return (
    <HudFrame label="Ritmo vs peso" accent={v.kind === 'faster' ? 'ok' : v.kind === 'slower' ? 'alert' : 'active'}>
      <div className="mb-2 flex items-start justify-between gap-2">
        <ul className="flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          <li className="flex items-center gap-1.5">
            <LineKey kind="dot" /> Carrera ≥ {PW_MIN_M / 1000} km
          </li>
          {v.kind !== 'insufficient' && (
            <li className="flex items-center gap-1.5">
              <LineKey kind="ideal" /> Tendencia
            </li>
          )}
        </ul>
        <button
          type="button"
          aria-pressed={table}
          onClick={() => setTable(!table)}
          className={`min-h-9 shrink-0 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${table ? 'border-ink text-ink' : 'border-line text-dim'}`}
        >
          {table ? 'Gráfico' : 'Tabla'}
        </button>
      </div>
      <Summary v={v} />
      {pw.points.length === 0 ? (
        <p className="py-6 text-center text-[0.625rem] uppercase tracking-[0.2em] text-dim">Sin carreras de {PW_MIN_M / 1000} km o más.</p>
      ) : table ? (
        <PWTable points={pw.points} onOpen={onOpen} />
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot pw={pw} targetKg={targetKg} width={width} onOpen={onOpen} />}
        </div>
      )}
    </HudFrame>
  );
}

function Plot({ pw, targetKg, width, onOpen }: { pw: ReturnType<typeof paceWeight>; targetKg: number; width: number; onOpen: (id: string) => void }) {
  const k = useUiScale();
  const [sel, setSel] = useState<number | null>(null);
  const keep = useKeepOnBlur(() => setSel(null));
  const clip = useId();
  const x = linear(pw.xMin, pw.xMax, M.l, width - M.r);
  const y = linear(pw.yMin, pw.yMax, M.t, H - M.b);
  const pts = pw.points.map((p) => ({ x: x(p.kg), y: y(p.paceS) }));
  const v = pw.verdict;
  const fit = v.kind === 'insufficient' ? null : v.fit;
  const xt = ticks(pw.xMin, pw.xMax, 5);
  const last = pts.length - 1;

  const onPointer = (e: PointerEvent<SVGRectElement>) => {
    const pt = localPoint(e, k);
    if (!pt) return;
    const { x: px, y: py } = pt;
    let best = -1;
    let bd = HIT * HIT;
    pts.forEach((p, i) => {
      const d = (p.x - px) ** 2 + (p.y - py) ** 2;
      if (d <= bd) (bd = d), (best = i);
    });
    setSel(best < 0 ? null : best);
  };
  const onKey = (e: KeyboardEvent<SVGSVGElement>) => {
    if (!pts.length) return;
    if (e.key === 'Escape') return setSel(null);
    const cur = sel ?? last;
    const next = e.key === 'ArrowLeft' ? cur - 1 : e.key === 'ArrowRight' ? cur + 1 : e.key === 'Home' ? 0 : e.key === 'End' ? last : null;
    if (next === null) return;
    e.preventDefault();
    setSel(Math.min(last, Math.max(0, next)));
  };
  const hp = sel !== null ? pw.points[sel] : undefined;
  const hxy = sel !== null ? pts[sel] : undefined;

  return (
    <div className="relative h-full" {...keep.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        tabIndex={0}
        role="group"
        aria-label="Ritmo según el peso de cada carrera. Flechas para recorrer en orden de fecha."
        onKeyDown={onKey}
        onFocus={() => sel === null && pts.length && setSel(last)}
        onBlur={keep.onBlur}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
      >
        {paceTicks(pw.yMin, pw.yMax).map((t) => (
          <g key={t}>
            <line x1={M.l} x2={width - M.r} y1={y(t)} y2={y(t)} stroke="var(--color-line)" />
            <text x={M.l - 6} y={y(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {fmtPace(t)}
            </text>
          </g>
        ))}
        {xt.map((t) => (
          <text key={t} x={x(t)} y={H - M.b + 13} textAnchor="middle" fontSize={9} fill="var(--color-dim)">
            {t % 1 ? t.toFixed(1) : t}
          </text>
        ))}
        <text x={width - M.r} y={H - 3} textAnchor="end" fontSize={8} fill="var(--color-dim)" letterSpacing="0.15em">
          PESO (KG) →
        </text>
        <clipPath id={clip}>
          <rect x={M.l} y={M.t} width={Math.max(0, width - M.l - M.r)} height={H - M.t - M.b} />
        </clipPath>
        {fit && (
          <line
            x1={x(pw.xMin)}
            x2={x(pw.xMax)}
            y1={y(fit.a + fit.b * pw.xMin)}
            y2={y(fit.a + fit.b * pw.xMax)}
            stroke="var(--color-dim)"
            strokeWidth={2}
            strokeDasharray="6 4"
            clipPath={`url(#${clip})`}
          />
        )}
        {pts.map((p, i) => (
          <circle key={pw.points[i]!.id} cx={p.x} cy={p.y} r={4} fill="var(--color-active)" stroke={i === last ? 'var(--color-ink)' : 'var(--color-panel)'} strokeWidth={2} />
        ))}
        {v.kind === 'faster' && v.atTarget !== null && (
          <g pointerEvents="none">
            <line x1={x(targetKg)} x2={x(targetKg)} y1={M.t} y2={H - M.b} stroke="var(--color-ok)" strokeOpacity={0.6} strokeDasharray="2 3" />
            <circle cx={x(targetKg)} cy={y(v.atTarget)} r={6} fill="var(--color-panel)" stroke="var(--color-ok)" strokeWidth={2} />
            {sel === null && (
              <text x={x(targetKg) + 10} y={y(v.atTarget) + 3} fontSize={9} fontWeight={700} fill="var(--color-ink)" paintOrder="stroke" stroke="var(--color-panel)" strokeWidth={3}>
                META {targetKg} → {fmtPace(v.atTarget)}
              </text>
            )}
          </g>
        )}
        {sel === null && pts[last] && (
          <text
            x={pts[last]!.x + (pts[last]!.x > width - 70 ? -9 : 9)}
            y={pts[last]!.y - 8}
            textAnchor={pts[last]!.x > width - 70 ? 'end' : 'start'}
            fontSize={9}
            fill="var(--color-ink)"
            paintOrder="stroke"
            stroke="var(--color-panel)"
            strokeWidth={3}
          >
            ÚLTIMA
          </text>
        )}
        {hxy && <circle cx={hxy.x} cy={hxy.y} r={7} fill="none" stroke="var(--color-ink)" strokeWidth={2} pointerEvents="none" />}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" onPointerDown={onPointer} onPointerMove={onPointer} />
      </svg>
      {hp && hxy && <Tip p={hp} x={hxy.x * k} width={width * k} onOpen={onOpen} />}
    </div>
  );
}

function Tip({ p, x, width, onOpen }: { p: PWPoint; x: number; width: number; onOpen: (id: string) => void }) {
  const left = x > width / 2;
  return (
    <div className="absolute top-0 min-w-28 border border-line bg-void/95 px-2.5 py-2" style={left ? { right: width - x + 12 } : { left: x + 12 }} role="status">
      <p className="hud-label mb-1">{fmtDay(p.day)}</p>
      <p className="text-sm font-bold tabular-nums text-ink">
        {fmtPace(p.paceS)}
        <span className="ml-1 text-[0.5625rem] font-normal text-dim">/KM</span>
      </p>
      <p className="text-[0.625rem] tabular-nums text-dim">
        {p.kg.toFixed(1)} kg · {p.km.toFixed(1)} km
      </p>
      <button type="button" onPointerDown={(e) => e.stopPropagation()} onClick={() => onOpen(p.id)} className="mt-1 text-[0.5625rem] font-bold uppercase tracking-[0.15em] text-active">
        Ver carrera ›
      </button>
    </div>
  );
}

function PWTable({ points, onOpen }: { points: readonly PWPoint[]; onOpen: (id: string) => void }) {
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Ritmo y peso por carrera</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Fecha</th>
            <th className="py-1 text-right font-normal">Peso</th>
            <th className="py-1 text-right font-normal">Km</th>
            <th className="py-1 text-right font-normal">Ritmo</th>
          </tr>
        </thead>
        <tbody>
          {[...points].reverse().map((p) => (
            <tr key={p.id} className="border-t border-line" onClick={() => onOpen(p.id)}>
              <td className="py-1.5 text-dim">{fmtDay(p.day)}</td>
              <td className="py-1.5 text-right text-ink">{p.kg.toFixed(1)}</td>
              <td className="py-1.5 text-right text-dim">{p.km.toFixed(1)}</td>
              <td className="py-1.5 text-right font-bold text-ink">{fmtPace(p.paceS)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
