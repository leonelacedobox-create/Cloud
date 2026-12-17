import { useMemo } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { linear, pathOf } from '@/core/chart/scale';
import { paceTicks } from '@/core/chart/paceSeries';
import { fmtPace } from '@/core/run/format';
import { kmPaceRows, paceDomain, paceProfile, type KmPaceRow } from '@/core/run/kmPace';
import { partialSplit } from '@/core/run/splits';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { useCrosshair } from './useCrosshair';
import { dec, int } from '@/core/format/number';

const H = 170;
const M = { l: 38, r: 10, t: 14, b: 20 };

interface Props {
  points: readonly { e: number; d: number }[];
  splitsMs: readonly number[];
  totalMs: number;
  targetPaceS: number | null;
}

/** Ritmo de cada km (escalón) sobre el perfil fino cada 100 m. Arriba = más rápido. La tabla es «Parciales». */
export function KmPaceChart({ points, splitsMs, totalMs, targetPaceS }: Props) {
  const rows = useMemo(() => {
    let at = 0;
    const splits = splitsMs.map((durationMs, i) => ({ km: i + 1, atMs: (at += durationMs), durationMs }));
    return kmPaceRows(splitsMs, partialSplit(points, splits, totalMs));
  }, [points, splitsMs, totalMs]);
  const profile = useMemo(() => paceProfile(points), [points]);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  if (rows.length < 2) return null;
  const full = rows.filter((r) => !r.partial);
  const avg = full.reduce((s, r) => s + r.paceS, 0) / Math.max(1, full.length);
  return (
    <HudFrame label="Ritmo por km" accent="active">
      <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-0.5 w-3.5 bg-active" aria-hidden /> Km
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block h-px w-3.5 bg-dim" aria-hidden /> Cada 100 m
        </li>
        <li className="flex items-center gap-1.5">
          <span className="inline-block w-3.5 border-t border-dashed border-ink" aria-hidden /> Prom. {fmtPace(avg)}
        </li>
        {targetPaceS !== null && (
          <li className="flex items-center gap-1.5">
            <span className="inline-block w-3.5 border-t-2 border-dotted border-ok" aria-hidden /> Obj. {fmtPace(targetPaceS)}
          </li>
        )}
      </ul>
      <div ref={ref} className="relative" style={{ height: H * k }}>
        {width > 0 && <Plot rows={rows} profile={profile} avg={avg} target={targetPaceS} width={width} />}
      </div>
    </HudFrame>
  );
}

function Plot({ rows, profile, avg, target, width }: { rows: readonly KmPaceRow[]; profile: readonly { d: number; paceS: number }[]; avg: number; target: number | null; width: number }) {
  const k = useUiScale();
  const [lo, hi] = paceDomain(rows, [target, avg]);
  const total = rows.at(-1)!.to;
  const x = linear(0, total, M.l, width - M.r);
  const y = linear(lo, hi, M.t, H - M.b); // más rápido (menos s) arriba
  const clampY = (p: number) => y(Math.min(hi, Math.max(lo, p)));
  const full = rows.filter((r) => !r.partial);
  const best = Math.min(...full.map((r) => r.paceS));
  const worst = Math.max(...full.map((r) => r.paceS));
  const color = (r: KmPaceRow) => (r.partial ? 'var(--color-dim)' : full.length > 1 && r.paceS === best ? 'var(--color-ok)' : full.length > 1 && r.paceS === worst ? 'var(--color-alert)' : 'var(--color-active)');
  const ch = useCrosshair(rows.map((r) => x((r.from + r.to) / 2)));
  const hr = ch.sel !== null ? rows[ch.sel] : undefined;
  const kmEvery = Math.ceil(rows.length / 8);
  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Ritmo por kilómetro, ${rows.length} tramos. Flechas para recorrer.`}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        {paceTicks(lo, hi, 4).map((t) => (
          <g key={t}>
            <line x1={M.l} x2={width - M.r} y1={y(t)} y2={y(t)} stroke="var(--color-line)" />
            <text x={M.l - 5} y={y(t) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {fmtPace(t)}
            </text>
          </g>
        ))}
        {profile.length > 1 && <path d={pathOf(profile.map((p) => ({ x: x(p.d), y: clampY(p.paceS) })))} fill="none" stroke="var(--color-dim)" strokeWidth={1} opacity={0.7} />}
        <line x1={M.l} x2={width - M.r} y1={y(avg)} y2={y(avg)} stroke="var(--color-ink)" strokeDasharray="4 3" />
        {target !== null && <line x1={M.l} x2={width - M.r} y1={y(target)} y2={y(target)} stroke="var(--color-ok)" strokeWidth={2} strokeDasharray="1 3" strokeLinecap="round" />}
        {rows.map((r, i) => (
          <g key={r.km} opacity={ch.sel === null || ch.sel === i ? 1 : 0.4}>
            <line x1={x(r.from) + 1} x2={x(r.to) - 1} y1={clampY(r.paceS)} y2={clampY(r.paceS)} stroke={color(r)} strokeWidth={3} strokeLinecap="round" strokeDasharray={r.partial ? '3 3' : undefined} />
            {i % kmEvery === 0 && (
              <text x={x((r.from + r.to) / 2)} y={H - 6} textAnchor="middle" fontSize={8} fill="var(--color-dim)">
                {r.partial ? `${dec(r.to / 1000)}` : r.km}
              </text>
            )}
          </g>
        ))}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {hr && ch.sel !== null && (
        <div
          className="pointer-events-none absolute top-0 min-w-28 border border-line bg-void/95 px-2.5 py-2"
          style={x((hr.from + hr.to) / 2) > width / 2 ? { right: (width - x((hr.from + hr.to) / 2)) * k + 12 } : { left: x((hr.from + hr.to) / 2) * k + 12 }}
          role="status"
        >
          <p className="hud-label mb-1">{hr.partial ? `Tramo final · ${int(hr.to - hr.from)} m` : `Km ${hr.km}`}</p>
          <p className="text-sm font-bold tabular-nums text-ink">
            {fmtPace(hr.paceS)} <span className="text-[0.5625rem] font-normal text-dim">/KM</span>
          </p>
          <p className={`text-[0.625rem] font-bold tabular-nums ${Math.round(hr.paceS - avg) === 0 ? 'text-dim' : hr.paceS > avg ? 'text-alert' : 'text-ok'}`}>
            {Math.round(hr.paceS - avg) === 0 ? '= promedio' : `${hr.paceS > avg ? '+' : '−'}${Math.abs(Math.round(hr.paceS - avg))} s vs prom.`}
          </p>
        </div>
      )}
    </div>
  );
}
