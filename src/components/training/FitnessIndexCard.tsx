import { useMemo } from "react";
import { HudFrame } from "@/components/hud/HudFrame";
import {
  CLAMP_PCT,
  LEVEL_TEXT,
  fitnessIndex,
  fmtMetric,
  indexLevel,
  type IndexLevel,
} from "@/core/training/fitnessIndex";
import { useStore } from "@/core/storage/persisted";
import { dayKey, fmtDay } from "@/core/time/dates";
import { runsStore } from "@/state/runs";
import { strengthStore } from "@/state/strength";
import { pct } from '@/core/format/number';

const TONE: Record<IndexLevel, string> = {
  down: "text-alert",
  flat: "text-active",
  up: "text-ok",
  strong: "text-ok",
};
const ACCENT = {
  down: "alert",
  flat: "active",
  up: "ok",
  strong: "ok",
} as const;
const short = (d: string) => fmtDay(d).slice(0, 5);

/** Índice de mejora física: el último mes contra el primero. Sin sensaciones: números. */
export function FitnessIndexCard() {
  const runs = useStore(runsStore);
  const sets = useStore(strengthStore);
  const today = dayKey();
  const fi = useMemo(
    () => fitnessIndex(runs, sets, today),
    [runs, sets, today],
  );
  if (!fi) return null;
  if (!fi.ready || fi.index === null)
    return (
      <HudFrame label="Índice de mejora física" accent="line">
        <p
          className="text-xs font-bold uppercase tracking-[0.1em] text-active"
          data-fitness="wait"
        >
          {fi.ready
            ? "Sin métricas comparables en el último mes: corré y entrená para medir."
            : `Midiendo tu base: faltan ${fi.waitDays} días para comparar contra el primer mes.`}
        </p>
        <p className="mt-1 text-[0.625rem] text-dim">
          Primer mes: {short(fi.start)} → {short(fi.firstEnd)}. Se compara con
          los últimos 28 días.
        </p>
        {fi.base.length > 0 && (
          <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">
            {fi.base.map((m) => (
              <div key={m.id} className="flex justify-between gap-2">
                <dt className="truncate">{m.label}</dt>
                <dd className="font-bold tabular-nums text-ink">
                  {fmtMetric(m.id, m.value)}
                </dd>
              </div>
            ))}
          </dl>
        )}
      </HudFrame>
    );
  const lvl = indexLevel(fi.index);
  const d = fi.index - 100;
  return (
    <HudFrame label="Índice de mejora física" accent={ACCENT[lvl]}>
      <div
        className="flex items-end justify-between gap-3"
        data-fitness={fi.index}
      >
        <div>
          <span className="hud-label">Vs primer mes</span>
          <p
            className={`text-5xl font-black leading-none tabular-nums ${TONE[lvl]}`}
          >
            {fi.index}
          </p>
          <p
            className={`text-[0.625rem] font-bold uppercase tracking-[0.12em] ${TONE[lvl]}`}
          >
            {d > 0 ? "+" : ""}
            {d} % · base 100
          </p>
        </div>
        <p
          className={`max-w-[55%] text-right text-[0.6875rem] font-bold uppercase leading-snug tracking-[0.08em] ${TONE[lvl]}`}
        >
          {LEVEL_TEXT[lvl]}
        </p>
      </div>
      <div className="@container">
        <table className="mt-3 w-full text-[0.625rem] uppercase tracking-[0.08em]">
          <caption className="sr-only">
            Cada métrica: primer mes, últimos 28 días y mejora
          </caption>
          <thead className="text-dim">
            <tr>
              <th scope="col" className="pb-1 text-left font-normal">
                Métrica
              </th>
              <th scope="col" className="pb-1 text-right font-normal">
                Inicio
              </th>
              <th scope="col" className="pb-1 text-right font-normal">
                Ahora
              </th>
              <th scope="col" className="w-[30%] pb-1 text-right font-normal">
                Mejora
              </th>
            </tr>
          </thead>
          <tbody>
            {fi.metrics.map((m) => (
              <tr
                key={m.id}
                className="border-t border-line"
                data-metric={m.id}
              >
                <th scope="row" className="py-1.5 text-left font-bold">
                  {m.label}
                </th>
                <td className="whitespace-nowrap py-1.5 text-right tabular-nums text-dim">
                  {fmtMetric(m.id, m.first)}
                </td>
                <td className="whitespace-nowrap py-1.5 pl-2 text-right font-bold tabular-nums text-ink">
                  {fmtMetric(m.id, m.now)}
                </td>
                <td className="py-1.5 pl-2">
                  <span className="flex items-center justify-end gap-1.5">
                    <span
                      className="relative hidden h-1.5 w-10 bg-line @min-[18rem]:block"
                      aria-hidden
                    >
                      <span className="absolute inset-y-0 left-1/2 w-px bg-dim" />
                      <span
                        className={`absolute inset-y-0 ${m.pct >= 0 ? "left-1/2 bg-ok" : "right-1/2 bg-alert"}`}
                        style={{
                          width: `${(Math.abs(m.pct) / CLAMP_PCT) * 50}%`,
                        }}
                      />
                    </span>
                    <b
                      className={`w-9 text-right tabular-nums ${m.pct > 0 ? "text-ok" : m.pct < 0 ? "text-alert" : "text-dim"}`}
                    >
                      {m.pct > 0 ? "+" : ""}
                      {pct(m.pct)}
                    </b>
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="mt-2 text-[0.625rem] text-dim">
        Primer mes {short(fi.start)} → {short(fi.firstEnd)} contra{" "}
        {short(fi.nowFrom)} → hoy. Cada métrica topa en ±{CLAMP_PCT} %.
      </p>
    </HudFrame>
  );
}
