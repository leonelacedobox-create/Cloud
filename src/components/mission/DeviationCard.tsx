import { HudFrame } from '@/components/hud/HudFrame';
import { deviationReport } from '@/core/mission/deviation';
import { int } from '@/core/format/number';
import type { MissionView } from '@/state/mission';

const gTxt = (g: number) => `${g > 0 ? '+' : g < 0 ? '−' : '±'}${int(Math.abs(g))} g`;

const HEAD = {
  behind: { tone: 'text-alert', accent: 'alert', icon: '▲', label: 'Sobre la curva ideal' },
  ahead: { tone: 'text-ok', accent: 'ok', icon: '▼', label: 'Bajo la curva ideal' },
  on: { tone: 'text-active', accent: 'active', icon: '■', label: 'Sobre la curva' },
} as const;

/** Desvío respecto de la recta ideal, en gramos, con su costo en kcal/km y el ritmo real vs. requerido. */
export function DeviationCard({ m }: { m: MissionView }) {
  if (m.accomplished) return null;
  const r = deviationReport(m.deviationKg, m.currentKg, m.plan, m.weights);
  const h = HEAD[r.status];
  const showRate = Number.isFinite(r.requiredGPerDay) && r.requiredGPerDay > 0;
  const rateOk = r.actualGPerDay !== null && r.actualGPerDay >= r.requiredGPerDay;
  const gap = r.actualGPerDay === null ? 0 : r.requiredGPerDay - r.actualGPerDay;

  return (
    <HudFrame label="Desvío de misión" accent={h.accent}>
      <div className="flex items-baseline justify-between gap-3">
        <span className={`text-4xl font-bold leading-none tabular-nums ${h.tone}`}>
          <span className="mr-1 text-2xl" aria-hidden>
            {h.icon}
          </span>
          {gTxt(r.grams)}
        </span>
        <span className={`text-right text-[0.625rem] font-bold uppercase tracking-[0.2em] ${h.tone}`}>{h.label}</span>
      </div>
      <p className="mt-3 text-[0.6875rem] uppercase leading-relaxed tracking-[0.1em] text-dim">
        {r.status === 'behind' && (
          <>
            Deuda: <b className="text-ink">{int(r.kcal)} kcal</b> ≈ <b className="text-ink">{r.km.toFixed(1)} km</b> de carrera.
          </>
        )}
        {r.status === 'ahead' && (
          <>
            Ventaja: <b className="text-ink">{int(r.kcal)} kcal</b>. No la regales.
          </>
        )}
        {r.status === 'on' && <>Dentro de ±100 g. Sostené el déficit.</>}
      </p>
      {showRate && (
        <>
          <dl className="mt-3 grid grid-cols-2 gap-2 border-t border-line pt-3">
            <div>
              <dt className="hud-label">Ritmo real 7d</dt>
              <dd className={`text-lg font-bold tabular-nums ${r.actualGPerDay === null ? 'text-dim' : rateOk ? 'text-ok' : 'text-alert'}`}>
                {r.actualGPerDay === null ? '—' : `${int(r.actualGPerDay)} g/día`}
              </dd>
            </div>
            <div>
              <dt className="hud-label">Requerido</dt>
              <dd className="text-lg font-bold tabular-nums text-ink">{int(r.requiredGPerDay)} g/día</dd>
            </div>
          </dl>
          <p
            className={`mt-2 text-[0.625rem] font-semibold uppercase tracking-[0.12em] ${r.actualGPerDay === null ? 'text-dim' : rateOk ? 'text-ok' : 'text-alert'}`}
          >
            {r.actualGPerDay === null
              ? 'Pesate al menos cada 3 días para medir ritmo.'
              : rateOk
                ? '✔ Ritmo suficiente para llegar a término.'
                : `✘ Faltan ${int(gap)} g/día. Ajustá déficit o sumá km.`}
          </p>
        </>
      )}
    </HudFrame>
  );
}
