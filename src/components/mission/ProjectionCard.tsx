import { HudFrame } from '@/components/hud/HudFrame';
import { PROJ_MIN_POINTS, PROJ_MIN_SPAN, PROJ_WINDOW, projection } from '@/core/mission/projection';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';

const kg = (v: number) => v.toFixed(1).replace('.', ',');
const kgw = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : '±'}${Math.abs(v).toFixed(2).replace('.', ',')}`;

/** Proyección a 30, 60 y 90 días: tu ritmo real contra el que exige el plan. */
export function ProjectionCard({ m }: { m: MissionView }) {
  const p = projection(m.weights, m.profile.targetWeight, m.profile.deadline, dayKey());
  if (p.kind === 'insufficient') {
    return (
      <HudFrame label="Proyección 30 · 60 · 90" accent="line">
        <p className="text-xs uppercase leading-relaxed tracking-[0.1em] text-dim">
          Hacen falta {PROJ_MIN_POINTS} pesajes en {PROJ_MIN_SPAN}+ días de las últimas {PROJ_WINDOW / 7} semanas. Tenés {p.points}.
        </p>
      </HudFrame>
    );
  }
  const last = p.rows[p.rows.length - 1]!;
  const tone = last.gapKg > 0.5 ? 'alert' : last.gapKg > 0 ? 'active' : 'ok';
  return (
    <HudFrame label="Proyección 30 · 60 · 90" accent={tone}>
      <dl className="grid grid-cols-2 gap-2 text-[0.625rem] uppercase tracking-[0.12em]">
        <div>
          <dt className="text-dim">Tu ritmo ({PROJ_WINDOW} d)</dt>
          <dd className={`text-sm font-bold tabular-nums ${p.rateKgWeek <= p.requiredKgWeek ? 'text-ok' : 'text-alert'}`}>{kgw(p.rateKgWeek)} kg/sem</dd>
        </div>
        <div className="text-right">
          <dt className="text-dim">Exigido</dt>
          <dd className="text-sm font-bold tabular-nums text-active">{kgw(p.requiredKgWeek)} kg/sem</dd>
        </div>
      </dl>
      <table className="mt-3 w-full text-xs">
        <caption className="sr-only">Peso proyectado a tu ritmo contra el exigido por el plan</caption>
        <thead>
          <tr className="hud-label">
            <th scope="col" className="pb-1 text-left font-normal">Días</th>
            <th scope="col" className="pb-1 text-right font-normal">Tu ritmo</th>
            <th scope="col" className="pb-1 text-right font-normal">Exigido</th>
            <th scope="col" className="pb-1 text-right font-normal">Brecha</th>
          </tr>
        </thead>
        <tbody>
          {p.rows.map((r) => (
            <tr key={r.days} className="border-t border-line">
              <th scope="row" className="py-2 text-left font-semibold">
                +{r.days} <span className="block text-[0.5625rem] font-normal tracking-[0.1em] text-dim">{fmtDay(r.day).slice(0, 5)}</span>
              </th>
              <td className={`py-2 text-right text-base font-bold tabular-nums ${r.reached ? 'text-ok' : ''}`}>{r.reached ? `✔ ${kg(m.profile.targetWeight)}` : kg(r.actualKg)}</td>
              <td className="py-2 text-right tabular-nums text-active">{kg(r.requiredKg)}</td>
              <td className={`py-2 text-right font-bold tabular-nums ${r.gapKg > 0 ? 'text-alert' : 'text-ok'}`}>{r.gapKg > 0 ? `+${kg(r.gapKg)}` : r.gapKg < 0 ? `−${kg(-r.gapKg)}` : '±0'}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className={`mt-2 text-[0.6875rem] font-semibold uppercase tracking-[0.08em] ${tone === 'ok' ? 'text-ok' : tone === 'active' ? 'text-active' : 'text-alert'}`}>
        {last.gapKg > 0 ? `A este ritmo, en 90 días te sobran ${kg(last.gapKg)} kg respecto del plan. Acelerá.` : 'A este ritmo llegás por delante del plan. No aflojes.'}
      </p>
    </HudFrame>
  );
}
