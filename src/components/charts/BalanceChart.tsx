import { useMemo, useState } from 'react';
import { svgBox, useChartWidth, useUiScale } from './scaled';
import { HudFrame } from '@/components/hud/HudFrame';
import type { Balance, BalanceBar } from '@/core/chart/balance';
import { linear } from '@/core/chart/scale';
import { int } from '@/core/format/number';
import { dayKey, fmtDay } from '@/core/time/dates';
import { balanceFor } from '@/state/balance';
import { useDiscipline } from '@/state/ledger';
import { useCrosshair } from './useCrosshair';

const H = 170;
const M = { l: 40, r: 8, t: 12, b: 22 };
const short = (k: string) => fmtDay(k).slice(0, 5);
const kg = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : ''}${Math.abs(v).toFixed(1)} kg`;
const kcal = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : ''}${int(Math.abs(v))}`;

function Verdict({ b }: { b: Balance }) {
  const real = b.realKg;
  return (
    <div className="mb-2">
      <dl className="grid grid-cols-2 gap-2">
        <div className="border border-line px-2.5 py-1.5">
          <dt className="hud-label">Teórico (lo anotado)</dt>
          <dd className="text-lg font-bold tabular-nums text-ink">{kg(b.theoKg)}</dd>
        </div>
        <div className="border border-line px-2.5 py-1.5">
          <dt className="hud-label">Real (balanza)</dt>
          <dd className="text-lg font-bold tabular-nums text-ink">{real === null ? '—' : kg(real)}</dd>
        </div>
      </dl>
      {b.verdict === 'underreport' && (
        <p className="mt-2 text-[0.6875rem] font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
          ▲ La balanza baja menos de lo que anotás. Estás comiendo más de lo que registrás: pesá todo, anotá todo.
        </p>
      )}
      {b.verdict === 'ahead' && (
        <p className="mt-2 text-[0.6875rem] uppercase leading-relaxed tracking-[0.1em] text-active">
          ▼ Bajás más que lo teórico: parte es agua y glucógeno. No relajes, se va a emparejar.
        </p>
      )}
      {b.verdict === 'consistent' && (
        <p className="mt-2 text-[0.6875rem] font-bold uppercase leading-relaxed tracking-[0.1em] text-ok">✔ Registro honesto: lo anotado coincide con la balanza.</p>
      )}
      {b.verdict === null && (
        <p className="mt-2 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">Hacen falta 10 días anotados y pesajes para comparar.</p>
      )}
      {b.unloggedDays > 0 && (
        <p className="mt-1 text-[0.625rem] uppercase tracking-[0.12em] text-alert">
          ✘ {b.unloggedDays} día{b.unloggedDays === 1 ? '' : 's'} sin registro fuera del cálculo
        </p>
      )}
    </div>
  );
}

/** Balance diario respecto del límite del plan (barras divergentes) + teórico vs. real. */
export function BalanceChart() {
  const d = useDiscipline();
  const today = dayKey();
  const b = useMemo(() => (d ? balanceFor(today, d.src, dayKey(new Date(d.src.profile.startDate))) : null), [d, today]);
  const [ref, width, k] = useChartWidth<HTMLDivElement>();
  const [table, setTable] = useState(false);
  if (!b) return null;

  return (
    <HudFrame label={`Balance calórico · ${b.bars.length} días`} accent={b.verdict === 'underreport' || b.overDays > b.loggedDays / 3 ? 'alert' : 'active'}>
      <Verdict b={b} />
      <div className="mb-2 flex items-start justify-between gap-2">
        <ul className="flex flex-wrap gap-x-4 gap-y-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          <li className="flex items-center gap-1.5">
            <span className="inline-block size-2.5 bg-ok" aria-hidden /> ▼ Bajo el límite
          </li>
          <li className="flex items-center gap-1.5">
            <span className="inline-block size-2.5 bg-alert" aria-hidden /> ▲ Excedido ({b.overDays})
          </li>
          <li className="flex items-center gap-1.5">
            <span className="text-mute" aria-hidden>
              ✕
            </span>{' '}
            Sin registro
          </li>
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
      {table ? (
        <BalanceTable bars={b.bars} />
      ) : (
        <div ref={ref} className="relative" style={{ height: H * k }}>
          {width > 0 && <Plot b={b} width={width} />}
        </div>
      )}
    </HudFrame>
  );
}

function Plot({ b, width }: { b: Balance; width: number }) {
  const k = useUiScale();
  const n = b.bars.length;
  const slot = (width - M.l - M.r) / Math.max(1, n);
  const bw = Math.max(2, Math.min(16, slot - 2));
  const cx = (i: number) => M.l + slot * i + slot / 2;
  const y = linear(b.yMin, b.yMax, H - M.b, M.t);
  const zero = y(0);
  const step = b.yMax - b.yMin > 3000 ? 1000 : 500;
  const yt: number[] = [];
  for (let v = Math.ceil(b.yMin / step) * step; v <= b.yMax; v += step) yt.push(v);
  const ch = useCrosshair(b.bars.map((_, i) => cx(i)));
  const hb = ch.sel !== null ? b.bars[ch.sel] : undefined;
  const labelEvery = Math.ceil(n / 5);

  return (
    <div className="relative h-full" {...ch.wrapProps}>
      <svg
        {...svgBox(width, H, k)}
        role="group"
        aria-label={`Exceso o margen calórico diario de ${n} días respecto del límite. Flechas para recorrer.`}
        className="block touch-pan-y outline-none focus-visible:outline-1 focus-visible:outline-brand"
        style={{ fontFamily: 'inherit' }}
        {...ch.svgProps}
      >
        {yt.map((v) => (
          <g key={v}>
            <line x1={M.l} x2={width - M.r} y1={y(v)} y2={y(v)} stroke="var(--color-line)" />
            <text x={M.l - 6} y={y(v) + 3} textAnchor="end" fontSize={9} fill="var(--color-dim)">
              {v === 0 ? 'LÍM' : kcal(v)}
            </text>
          </g>
        ))}
        <line x1={M.l} x2={width - M.r} y1={zero} y2={zero} stroke="var(--color-ink)" strokeWidth={1.5} />
        {b.bars.map((bar, i) => {
          const sel = ch.sel === i;
          const dim = ch.sel !== null && !sel ? 0.45 : 1;
          if (bar.excess === null)
            return (
              <text key={bar.day} x={cx(i)} y={zero + 4} textAnchor="middle" fontSize={10} fill="var(--color-mute)">
                ✕
              </text>
            );
          const top = Math.min(y(bar.excess), zero);
          const h = Math.max(1, Math.abs(y(bar.excess) - zero));
          const color = bar.excess > 0 ? 'var(--color-alert)' : 'var(--color-ok)';
          return bar.today ? (
            <rect key={bar.day} x={cx(i) - bw / 2 + 1} y={top + 1} width={Math.max(0, bw - 2)} height={Math.max(0, h - 2)} fill="none" stroke={color} strokeWidth={2} opacity={dim} />
          ) : (
            <rect key={bar.day} x={cx(i) - bw / 2} y={top} width={bw} height={h} fill={color} opacity={dim} />
          );
        })}
        {b.bars.map((bar, i) =>
          i % labelEvery === (n - 1) % labelEvery ? (
            <text key={bar.day} x={cx(i)} y={H - 7} textAnchor="middle" fontSize={8} fill={bar.today ? 'var(--color-ink)' : 'var(--color-dim)'}>
              {bar.today ? 'HOY' : short(bar.day)}
            </text>
          ) : null,
        )}
        <rect x={M.l} y={0} width={Math.max(0, width - M.l - M.r)} height={H - M.b} fill="transparent" {...ch.captureProps} />
      </svg>
      {hb && ch.sel !== null && <Tip bar={hb} x={(cx(ch.sel)) * k} width={width * k} />}
    </div>
  );
}

function Tip({ bar, x, width }: { bar: BalanceBar; x: number; width: number }) {
  const left = x > width / 2;
  const over = (bar.excess ?? 0) > 0;
  return (
    <div className="pointer-events-none absolute top-0 min-w-36 border border-line bg-void/95 px-2.5 py-2" style={left ? { right: width - x + 12 } : { left: x + 12 }} role="status">
      <p className="hud-label mb-1">
        {fmtDay(bar.day)}
        {bar.today ? ' · en curso' : ''}
      </p>
      {bar.excess === null ? (
        <p className="text-[0.6875rem] font-bold uppercase text-alert">✘ Sin registro</p>
      ) : (
        <>
          <p className={`text-sm font-bold tabular-nums ${over ? 'text-alert' : 'text-ok'}`}>
            {over ? '▲' : '▼'} {kcal(bar.excess)} kcal
          </p>
          <p className="text-[0.625rem] tabular-nums text-dim">
            Comido {int(bar.eaten)} · Límite {int(bar.limit)}
            {bar.burned > 0 ? ` + ${int(bar.burned)}` : ''}
          </p>
          {bar.deficit !== null && <p className="text-[0.625rem] tabular-nums text-dim">Déficit real {int(bar.deficit)} kcal</p>}
        </>
      )}
    </div>
  );
}

function BalanceTable({ bars }: { bars: readonly BalanceBar[] }) {
  return (
    <div className="max-h-64 overflow-y-auto">
      <table className="w-full text-left text-xs tabular-nums">
        <caption className="sr-only">Balance diario respecto del límite</caption>
        <thead className="hud-label">
          <tr>
            <th className="py-1 font-normal">Día</th>
            <th className="py-1 text-right font-normal">Comido</th>
            <th className="py-1 text-right font-normal">Límite</th>
            <th className="py-1 text-right font-normal">Balance</th>
          </tr>
        </thead>
        <tbody>
          {[...bars].reverse().map((b) => (
            <tr key={b.day} className="border-t border-line">
              <td className="py-1.5 text-dim">{short(b.day)}</td>
              <td className="py-1.5 text-right text-ink">{b.excess === null ? '—' : int(b.eaten)}</td>
              <td className="py-1.5 text-right text-dim">{int(b.limit + b.burned)}</td>
              <td className={`py-1.5 text-right font-bold ${b.excess === null ? 'text-mute' : b.excess > 0 ? 'text-alert' : 'text-ok'}`}>
                {b.excess === null ? '✘ s/r' : `${b.excess > 0 ? '▲' : '▼'} ${kcal(b.excess)}`}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
