import { useState, type FormEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { avgSteps, clampSteps, STEP_GOALS, stepsKm, STEPS_MAX, STEPS_TRAIN, walkKcal, type StepGoal } from '@/core/body/steps';
import { useStore } from '@/core/storage/persisted';
import { addDays, dayKey } from '@/core/time/dates';
import { addSteps, daysStore, getDay, setSteps } from '@/state/days';
import { useActivity } from '@/state/exercise';
import { buzz } from '@/state/feedback';
import { notify } from '@/state/notify';
import { profileStore } from '@/state/profile';
import { setSetting, settingsStore } from '@/state/settings';
import { dec, int } from '@/core/format/number';

const GOALS = STEP_GOALS.map((g) => ({ value: String(g) as `${StepGoal}`, label: `${g / 1000}k` }));
const fmt = int;

/** Pasos del día: carga rápida o el total del podómetro. 10.000 cuentan como día entrenado. */
export function StepsCard({ kg }: { kg: number }) {
  const days = useStore(daysStore);
  const { stepGoal } = useStore(settingsStore);
  const heightCm = useStore(profileStore)?.bio?.heightCm ?? 172;
  const act = useActivity();
  const today = dayKey();
  const steps = getDay(days, today).steps ?? 0;
  const [txt, setTxt] = useState('');
  const avg7 = avgSteps(Array.from({ length: 7 }, (_, i) => getDay(days, addDays(today, -(i + 1))).steps));
  const pct = Math.min(1, steps / stepGoal);
  const trained = steps >= STEPS_TRAIN;
  const goalHit = steps >= stepGoal;

  const crossed = (before: number, after: number) => {
    if (before < STEPS_TRAIN && after >= STEPS_TRAIN) notify({ tone: 'ok', title: `${fmt(STEPS_TRAIN)} pasos`, body: 'Cuenta como día entrenado.' });
    else if (before < stepGoal && after >= stepGoal) notify({ tone: 'ok', title: 'Meta de pasos cumplida', body: `${fmt(after)} hoy.` });
  };
  const add = (n: number) => {
    addSteps(n);
    buzz('confirm');
    crossed(steps, clampSteps(steps + n));
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    const n = Number(txt.replace(/\D/g, ''));
    if (!Number.isFinite(n) || n > STEPS_MAX) return;
    setSteps(n);
    crossed(steps, clampSteps(n));
    setTxt('');
  };

  return (
    <HudFrame label="Pasos · hoy" accent={goalHit ? 'ok' : trained ? 'ok' : steps ? 'active' : 'line'}>
      <div className="flex flex-wrap items-end justify-between gap-2" data-steps={steps}>
        <p className={`text-[2rem] font-black leading-none tabular-nums ${goalHit ? 'text-ok' : 'text-ink'}`}>
          {fmt(steps)}
          <span className="text-sm text-dim"> / {fmt(stepGoal)}</span>
        </p>
        <Segmented label="Meta de pasos" value={String(stepGoal) as `${StepGoal}`} options={GOALS} onChange={(v) => setSetting('stepGoal', Number(v) as StepGoal)} />
      </div>
      <div className="mt-2 h-2 bg-line" aria-hidden>
        <div className={`bar-fill h-full ${goalHit ? 'bg-ok' : 'bg-active'}`} style={{ width: `${pct * 100}%` }} />
      </div>
      <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim" data-steps-info>
        ≈ {dec(stepsKm(steps, heightCm))} km · ≈ {walkKcal(steps, act.km, kg, heightCm)} kcal caminando
        {act.km > 0 ? ' (sin la carrera)' : ''} · <span className="text-dim">no suman al presupuesto</span>
      </p>
      <p className={`mt-1 text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${trained ? 'text-ok' : 'text-dim'}`}>
        {trained ? '✔ Cuenta como día entrenado' : `Faltan ${fmt(STEPS_TRAIN - steps)} para el día entrenado`}
        {avg7 !== null && <span className="font-normal text-dim"> · prom. 7 días {fmt(avg7)}</span>}
      </p>
      <div className="mt-3 grid grid-cols-3 gap-2">
        {[500, 1000, 2500].map((n) => (
          <button key={n} type="button" onClick={() => add(n)} aria-label={`Sumar ${fmt(n)} pasos`} className="min-h-11 border border-line text-xs font-bold tabular-nums text-ink active:bg-void">
            +{fmt(n)}
          </button>
        ))}
      </div>
      <form onSubmit={submit} className="mt-2 flex gap-2">
        <label className="flex min-h-11 min-w-0 flex-1 items-center border border-line bg-void px-3 focus-within:border-brand">
          <span className="sr-only">Total del podómetro</span>
          <input
            inputMode="numeric"
            value={txt}
            onChange={(e) => setTxt(e.target.value)}
            placeholder="Total del podómetro"
            className="min-w-0 flex-1 bg-transparent text-sm font-bold text-ink outline-none placeholder:font-normal placeholder:text-dim"
          />
        </label>
        <button type="submit" disabled={!txt.trim()} className="min-h-11 border border-brand px-3 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-brand disabled:opacity-30">
          Cargar
        </button>
      </form>
    </HudFrame>
  );
}
