import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Slider } from '@/components/ui/Slider';
import { int } from '@/core/format/number';
import { predictArrival } from '@/core/mission/predict';
import { extraKcalDay, gapToDeadline, scenarioBase, scenarioEta } from '@/core/mission/scenario';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';

const plural = (n: number, s: string) => `${n} ${s}${n === 1 ? '' : 's'}`;

/** «¿Y si…?»: recortar kcal o sumar km mueve la fecha de llegada. */
export function ScenarioCard({ m }: { m: MissionView }) {
  const [open, setOpen] = useState(false);
  const [less, setLess] = useState(0);
  const [km, setKm] = useState(0);
  const today = dayKey();
  const pred = predictArrival(m.weights, m.profile.targetWeight, m.profile.deadline, today);
  const base = scenarioBase(pred, m.currentKg);
  const extra = extraKcalDay(less, km, base.kg);
  const r = scenarioEta(base, m.profile.targetWeight, m.profile.deadline, today, extra);
  const gap = gapToDeadline(base, m.profile.targetWeight, m.profile.deadline, today);
  const tone = r.kind === 'never' || r.vsDeadline > 2 ? 'alert' : r.vsDeadline <= 0 ? 'ok' : 'active';
  const txt = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' }[tone];

  if (!open)
    return (
      <button
        type="button"
        onClick={() => setOpen(true)}
        className="flex min-h-12 w-full items-center justify-between border border-line bg-panel px-4 text-[0.6875rem] font-bold uppercase tracking-[0.2em] text-dim"
      >
        <span>¿Y si…? Simular escenarios</span>
        <span className="text-active">›</span>
      </button>
    );

  return (
    <HudFrame label="Simulador · ¿y si…?" accent={tone}>
      <Slider label="Comer menos por día" value={less} min={0} max={600} step={50} onChange={setLess} display={less ? `−${less} kcal` : '0'} />
      <Slider label="Correr más por semana" value={km} min={0} max={30} step={1} onChange={setKm} display={km ? `+${km} km` : '0'} />
      <div className="mt-2 border-t border-line pt-3">
        <p className="hud-label">Nueva llegada{extra > 0 ? ` · +${int(extra)} kcal/día de déficit` : ''}</p>
        {r.kind === 'never' ? (
          <p className="text-3xl font-black uppercase text-alert">Nunca</p>
        ) : (
          <>
            <p className={`text-3xl font-bold tabular-nums ${txt}`}>{fmtDay(r.date)}</p>
            <p className={`text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${txt}`}>
              {r.vsDeadline > 0 ? `▲ ${plural(r.vsDeadline, 'día')} tarde` : r.vsDeadline < 0 ? `▼ ${plural(-r.vsDeadline, 'día')} antes` : '■ Justo en el límite'}
              <span className="font-normal text-dim"> · {(r.slope * 7).toFixed(2)} kg/sem</span>
            </p>
          </>
        )}
        {base.assumed && <p className="mt-1 text-[0.5625rem] uppercase tracking-[0.12em] text-mute">Sin ritmo medido esta semana: se calcula sólo con el déficit extra.</p>}
      </div>
      <div className="mt-3 border-t border-line pt-3">
        <p className="hud-label mb-1">Para llegar justo al límite</p>
        {gap ? (
          <p className="text-[0.6875rem] uppercase leading-relaxed tracking-[0.1em] text-ink">
            −{int(Math.ceil(gap.kcalDay / 10) * 10)} kcal/día <span className="text-dim">ó</span> +{Math.ceil(gap.kmWeek)} km/semana
            <span className="block text-[0.625rem] text-dim">sobre lo que venís haciendo</span>
          </p>
        ) : (
          <p className="text-[0.6875rem] font-bold uppercase tracking-[0.1em] text-ok">✔ Con el ritmo actual alcanza. Sostenelo.</p>
        )}
      </div>
      <button type="button" onClick={() => (setOpen(false), setLess(0), setKm(0))} className="mt-3 min-h-11 w-full text-[0.625rem] font-bold uppercase tracking-[0.2em] text-mute">
        Cerrar simulador
      </button>
    </HudFrame>
  );
}
