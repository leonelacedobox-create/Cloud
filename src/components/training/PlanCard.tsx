import { HudFrame } from '@/components/hud/HudFrame';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { PLAN_LABEL, type PlanDay, type PlanStatus } from '@/core/training/weekPlan';
import { dayKey, fmtDay } from '@/core/time/dates';
import { rebuildWeekPlan, usePlanView } from '@/state/plan';

const WD = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];
const STATUS: Record<PlanStatus, { txt: string; cls: string }> = {
  done: { txt: '✔ Hecho', cls: 'border-ok text-ok' },
  partial: { txt: 'A medias', cls: 'border-active text-active' },
  swapped: { txt: 'Cambiado', cls: 'border-active text-active' },
  missed: { txt: '✘ Fallado', cls: 'border-alert text-alert' },
  before: { txt: 'Antes del plan', cls: 'border-line text-dim' },
  today: { txt: 'Hoy', cls: 'border-brand bg-brand text-void' },
  upcoming: { txt: '', cls: 'border-transparent text-dim' },
};

const target = (p: PlanDay) =>
  p.kind === 'run' || p.kind === 'long' ? `${p.km} km` : p.kind === 'strength' ? 'Series + reto 100' : p.kind === 'hiit' ? '≥ 10 min' : '≥ 20 min suave';

/** Semana armada sola con lo que venís haciendo: cada día lo suyo, juzgado contra lo registrado. */
export function PlanCard() {
  const today = dayKey();
  const v = usePlanView(today);
  if (!v) return null;
  const missed = v.rows.filter((r) => r.status === 'missed').length;
  const b = v.plan.basis;
  return (
    <HudFrame label="Plan semanal" accent={missed ? 'alert' : v.doneN === 7 ? 'ok' : 'active'}>
      <p className="mb-2 flex justify-between text-[0.625rem] uppercase tracking-[0.15em] text-dim" data-plan-sum>
        <span>
          <b className="text-sm tabular-nums text-ink">{v.doneN}</b>/7 cumplidos{missed ? <b className="text-alert"> · {missed} fallado{missed > 1 ? 's' : ''}</b> : null}
        </span>
        <span className="tabular-nums">
          <b className="text-ink">{v.kmDone.toFixed(1)}</b>/{v.kmPlan} km
        </span>
      </p>
      <ol className="flex flex-col" aria-label="Días del plan">
        {v.rows.map(({ p, done, status }, i) => {
          const s = STATUS[status];
          const isToday = p.day === today;
          return (
            <li key={p.day} className={`flex min-h-11 items-center gap-2 border-b border-line py-1 last:border-b-0 ${isToday ? 'bg-void' : ''}`} data-plan-day={status}>
              <span className={`w-14 shrink-0 text-[0.625rem] font-bold uppercase tracking-[0.1em] ${isToday ? 'text-brand' : 'text-dim'}`}>
                {WD[i]} {p.day.slice(8)}
              </span>
              <span className="min-w-0 flex-1">
                <span className="block text-xs font-bold uppercase tracking-[0.1em]">{PLAN_LABEL[p.kind]}</span>
                <span className="block text-[0.625rem] text-dim">
                  {target(p)}
                  {(p.kind === 'run' || p.kind === 'long') && done.km > 0 ? ` · hecho ${done.km.toFixed(1)}` : ''}
                  {p.movedFrom ? ` · movido del ${fmtDay(p.movedFrom).slice(0, 5)}` : ''}
                </span>
              </span>
              {s.txt && <span className={`shrink-0 border px-1.5 py-0.5 text-[0.5625rem] font-bold uppercase tracking-[0.1em] ${s.cls}`}>{s.txt}</span>}
            </li>
          );
        })}
      </ol>
      <p className="mt-2 text-[0.625rem] text-dim">
        Base: {b.avgWeeklyKm} km/sem en 4 semanas, {b.runsPerWeek} salidas/sem → meta {b.targetKm} km
        {b.level === 'overload' ? ' (descarga por sobrecarga)' : b.level === 'low' ? ' (un día más: venías aflojando)' : ''}.
      </p>
      <ConfirmButton onConfirm={() => rebuildWeekPlan()} tone="active" className="mt-2 min-h-11">
        Rehacer plan con los datos de hoy
      </ConfirmButton>
    </HudFrame>
  );
}
