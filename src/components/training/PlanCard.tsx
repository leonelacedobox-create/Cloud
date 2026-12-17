import { HudFrame } from '@/components/hud/HudFrame';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { PLAN_LABEL, type PlanDay, type PlanStatus } from '@/core/training/weekPlan';
import { INTENSITY } from '@/core/training/intensity';
import { dayKey } from '@/core/time/dates';
import { notify } from '@/state/notify';
import { rebuildWeekPlan, rescheduleMissed, usePlanView } from '@/state/plan';
import { dec, num } from '@/core/format/number';

const WD = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];
const STATUS: Record<PlanStatus, { txt: string; cls: string }> = {
  done: { txt: '✔ Hecho', cls: 'border-ok text-ok' },
  partial: { txt: 'A medias', cls: 'border-active text-active' },
  swapped: { txt: 'Cambiado', cls: 'border-active text-active' },
  missed: { txt: '✘ Fallado', cls: 'border-alert text-alert' },
  moved: { txt: 'Movido', cls: 'border-line text-dim' },
  before: { txt: 'Antes del plan', cls: 'border-line text-dim' },
  today: { txt: 'Hoy', cls: 'border-brand bg-brand text-void' },
  upcoming: { txt: '', cls: 'border-transparent text-dim' },
};

const wd = (d: string) => WD[(new Date(`${d}T12:00:00`).getDay() + 6) % 7];

function move(day: string) {
  const r = rescheduleMissed(day);
  if (!r.ok) {
    notify({ tone: 'alert', title: 'No se reprograma', body: r.reason });
    return;
  }
  if ('folded' in r) notify({ tone: 'active', title: 'Se suma al fondo', body: `No queda día libre: +${r.km} km el ${wd(r.to)}. Se paga igual.` });
  else
    notify({
      tone: 'active',
      title: `Movido al ${wd(r.to)}`,
      body: `Pisa ${PLAN_LABEL[r.replaced].toLowerCase()}${r.km !== undefined ? `: ${r.km} km con interés (+10 %)` : ''}. Sin más excusas.`,
    });
}

const target = (p: PlanDay, km?: number) =>
  p.kind === 'run' || p.kind === 'long' ? `${num(km ?? p.km ?? 0)} km` : p.kind === 'strength' ? 'Series + reto 100' : p.kind === 'hiit' ? '≥ 10 min' : '≥ 20 min suave';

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
          <b className="text-ink">{dec(v.kmDone)}</b>/{num(v.kmPlan)} km
        </span>
      </p>
      <ol className="flex flex-col" aria-label="Días del plan">
        {v.rows.map(({ p, done, status, movable, intensity, km }, i) => {
          const s = STATUS[status];
          const isToday = p.day === today;
          return (
            <li key={p.day} className={`flex min-h-11 flex-wrap items-center gap-2 border-b border-line py-1 last:border-b-0 ${isToday ? 'bg-void' : ''}`} data-plan-day={status}>
              <span className={`w-14 shrink-0 text-[0.625rem] font-bold uppercase tracking-[0.1em] ${isToday ? 'text-brand' : 'text-dim'}`}>
                {WD[i]} {p.day.slice(8)}
              </span>
              {/* angosto: el botón baja al renglón siguiente antes de partir la palabra */}
              <span className="min-w-[6.5rem] flex-1">
                <span className="block text-xs font-bold uppercase tracking-[0.1em]">{PLAN_LABEL[p.kind]}</span>
                <span className="block text-[0.625rem] text-dim">
                  {target(p, km)}
                  {intensity !== 'standard' ? ` · ${INTENSITY[intensity].label.toLowerCase()}` : ''}
                  {(p.kind === 'run' || p.kind === 'long') && done.km > 0 ? ` · hecho ${dec(done.km)}` : ''}
                  {p.movedFrom ? ` · movido del ${wd(p.movedFrom)} ${p.movedFrom.slice(8)}` : ''}
                  {p.movedTo ? ` · pasó al ${wd(p.movedTo)} ${p.movedTo.slice(8)}` : ''}
                </span>
              </span>
              {movable && (
                <button
                  type="button"
                  onClick={() => move(p.day)}
                  className="ml-auto min-h-11 shrink-0 border border-alert px-2 text-[0.5625rem] font-bold uppercase tracking-[0.1em] text-alert active:bg-alert active:text-void"
                  aria-label={`Reprogramar ${PLAN_LABEL[p.kind]} del ${WD[i]} ${p.day.slice(8)} (fallado)`}
                >
                  ✘ Reprogramar
                </button>
              )}
              {s.txt && !movable && <span className={`shrink-0 border px-1.5 py-0.5 text-[0.5625rem] font-bold uppercase tracking-[0.1em] ${s.cls}`}>{s.txt}</span>}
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
