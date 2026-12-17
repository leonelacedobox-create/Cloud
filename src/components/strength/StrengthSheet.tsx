import { useEffect, useRef, useState } from 'react';
import { Sheet } from '@/components/ui/Sheet';
import { beep, unlockAudio } from '@/core/audio/beep';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { EXERCISE_IDS, EXERCISES, repEquivalent, REST_S, strengthDay, STRENGTH_MIN_EQ, type Exercise, type StrengthSet } from '@/core/strength/strength';
import { dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { notify } from '@/state/notify';
import { deleteSet, logSet, strengthStore } from '@/state/strength';
import { buzz } from '@/state/feedback';
import { settingsStore, setSetting } from '@/state/settings';
import { adjustTarget, bestSet, isNewBest, setProgress, type SetProgress } from '@/core/strength/sets';
import { fmtDay } from '@/core/time/dates';
import { INTENSITY, intensityPlan, type Intensity } from '@/core/training/intensity';
import { daysStore, intensityOf } from '@/state/days';
import { int } from '@/core/format/number';

interface Props {
  open: boolean;
  onClose: () => void;
  kg: number;
}

/** Consola de fuerza: contador de reps a pulgar, cronómetro de plancha y descanso entre series. */
export function StrengthSheet({ open, onClose, kg }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title="Módulo de fuerza">
      {open && <Console kg={kg} />}
    </Sheet>
  );
}

function Console({ kg }: { kg: number }) {
  const [ex, setEx] = useState<Exercise>('pushups');
  const [restUntil, setRestUntil] = useState<number | null>(null);
  const sets = useStore(strengthStore);
  const today = dayKey();
  const day = strengthDay(sets, today);
  const def = EXERCISES[ex];
  const base = useStore(settingsStore).setPlan;
  const intensity = intensityOf(useStore(daysStore), today);
  const plan = intensityPlan(base, intensity);

  const prog = setProgress(sets, today, ex, plan);
  const done = (amount: number) => {
    const record = isNewBest(sets, ex, amount, Date.now());
    if (logSet(ex, amount, kg)) {
      buzz('setDone');
      setRestUntil(Date.now() + REST_S * 1000);
      const after = day.eq + repEquivalent(ex, amount);
      const t = plan[ex];
      const unit = def.mode === 'time' ? ' s' : '';
      if (record) notify({ tone: 'ok', log: true, title: `Récord: ${def.label}`, body: `${amount}${unit} en una serie. Nadie te lo regaló.` });
      if (!prog.complete && prog.hit + (amount >= t.reps ? 1 : 0) >= t.sets)
        notify({ tone: 'ok', title: `Plan cumplido: ${def.label}`, body: `${t.sets} × ${t.reps}${unit}. Siguiente ejercicio.` });
      if (day.eq < STRENGTH_MIN_EQ && after >= STRENGTH_MIN_EQ)
        notify({ tone: 'ok', title: 'Fuerza: día entrenado', body: `${int(after)} reps equivalentes. Cuenta para la racha.` });
    }
  };

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-4 gap-1.5" role="radiogroup" aria-label="Ejercicio">
        {EXERCISE_IDS.map((id) => (
          <button
            key={id}
            type="button"
            role="radio"
            aria-checked={id === ex}
            onClick={() => setEx(id)}
            className={`min-h-12 border text-[0.625rem] font-bold uppercase tracking-[0.1em] ${id === ex ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
          >
            {EXERCISES[id].label}
          </button>
        ))}
      </div>

      <PlanBar ex={ex} prog={prog} best={bestSet(sets, ex)} intensity={intensity} />

      {restUntil && <Rest until={restUntil} onEnd={() => setRestUntil(null)} />}

      {def.mode === 'reps' ? <RepCounter key={ex} ex={ex} goal={plan[ex].reps} onDone={done} /> : <PlankTimer target={plan.plank.reps} onDone={done} />}

      <section className="border-t border-line pt-3">
        <div className="mb-2 flex items-baseline justify-between">
          <h3 className="hud-caption">Hoy · {day.sets} series</h3>
          <span className={`text-[0.625rem] font-bold uppercase tracking-[0.15em] ${day.valid ? 'text-ok' : 'text-active'}`}>
            {int(day.eq)}/{STRENGTH_MIN_EQ} eq · +{int(day.kcal)} kcal
          </span>
        </div>
        <TodaySets sets={sets.filter((s) => s.date === today)} />
      </section>
    </div>
  );
}

function RepCounter({ ex, goal, onDone }: { ex: Exercise; goal: number; onDone: (n: number) => void }) {
  const [n, setN] = useState(0);
  const add = (d: number) => {
    unlockAudio();
    setN((v) => Math.max(0, Math.min(500, v + d)));
    if (d > 0) buzz('tap');
  };
  return (
    <div className="flex flex-col gap-2">
      <button
        type="button"
        onClick={() => add(1)}
        className="flex h-48 flex-col items-center justify-center border-2 border-active bg-void active:bg-active/15"
      >
        <span className="text-8xl font-black leading-none tabular-nums text-active">{n}</span>
        <span className="mt-2 hud-label">Tocá para sumar · {EXERCISES[ex].label}</span>
      </button>
      <div className="grid grid-cols-5 gap-2">
        <Small onClick={() => add(-1)} label="−1" />
        <Small onClick={() => add(5)} label="+5" />
        <Small onClick={() => add(10)} label="+10" />
        <Small onClick={() => setN(0)} label="0" />
        <Small onClick={() => setN(goal)} label={`=${goal}`} aria={`Cargar el objetivo: ${goal}`} />
      </div>
      <button
        type="button"
        disabled={n === 0}
        onClick={() => (onDone(n), setN(0))}
        className="min-h-14 bg-ok text-xs font-black uppercase tracking-[0.25em] text-void disabled:bg-line disabled:text-mute"
      >
        Cerrar serie · {n} reps
      </button>
    </div>
  );
}

function PlankTimer({ target, onDone }: { target: number; onDone: (secs: number) => void }) {
  const [start, setStart] = useState<number | null>(null);
  const now = useNow(start ? 200 : 60_000);
  const hit = useRef(false);
  const ms = start ? now.getTime() - start : 0;
  const secs = Math.floor(ms / 1000);

  useEffect(() => {
    if (start && !hit.current && secs >= target) {
      hit.current = true;
      beep(1320, 180, 3, 100);
      buzz('setGoal');
    }
  }, [secs, target, start]);

  const toggle = () => {
    unlockAudio();
    if (start) {
      const s = Math.floor((Date.now() - start) / 1000);
      setStart(null);
      if (s > 0) onDone(s);
    } else {
      hit.current = false;
      beep(880, 80);
      setStart(Date.now());
    }
  };
  const pct = Math.min(1, ms / (target * 1000));
  const reached = secs >= target;

  return (
    <div className="flex flex-col gap-2">
      <button
        type="button"
        onClick={toggle}
        className={`relative flex h-48 flex-col items-center justify-center overflow-hidden border-2 bg-void ${reached ? 'border-ok' : start ? 'border-active' : 'border-line'}`}
      >
        <span className={`absolute inset-x-0 bottom-0 ${reached ? 'bg-ok/15' : 'bg-active/15'}`} style={{ height: `${pct * 100}%` }} aria-hidden />
        <span className={`relative text-7xl font-black leading-none tabular-nums ${reached ? 'text-ok' : start ? 'text-active' : 'text-ink'}`}>{fmtDuration(ms)}</span>
        <span className="relative mt-2 hud-label">{start ? 'Tocá para terminar la serie' : `Tocá para arrancar · objetivo ${target}s`}</span>
      </button>
    </div>
  );
}

function Rest({ until, onEnd }: { until: number; onEnd: () => void }) {
  const now = useNow(250);
  const left = Math.max(0, until - now.getTime());
  const ended = left === 0;
  useEffect(() => {
    if (!ended) return;
    beep(988, 150, 2, 90);
    buzz('routineGo');
    onEnd();
  }, [ended, onEnd]);
  return (
    <div className="flex items-center justify-between border border-water-lite bg-water-lite/10 px-3 py-2" role="timer">
      <span className="text-[0.625rem] font-bold uppercase tracking-[0.2em] text-water-lite">Descanso</span>
      <span className="text-2xl font-black tabular-nums text-water-lite">{fmtDuration(left + 999)}</span>
      <button type="button" onClick={onEnd} className="min-h-11 border border-line px-2 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
        Saltar
      </button>
    </div>
  );
}

function Small({ onClick, label, aria }: { onClick: () => void; label: string; aria?: string }) {
  return (
    <button type="button" onClick={onClick} aria-label={aria} className="min-h-12 border border-line text-sm font-bold tabular-nums text-ink active:bg-void">
      {label}
    </button>
  );
}

function TodaySets({ sets }: { sets: readonly StrengthSet[] }) {
  const [armed, setArmed] = useState<string | null>(null);
  if (!sets.length) return <p className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">Sin series hoy.</p>;
  return (
    <ul>
      {[...sets].reverse().map((s) => (
        <li key={s.id} className="flex min-h-11 items-center gap-3 border-b border-line py-1 last:border-b-0">
          <span className="flex-1 text-xs font-bold uppercase tracking-[0.1em]">{EXERCISES[s.ex].label}</span>
          <span className="text-sm font-bold tabular-nums">{EXERCISES[s.ex].mode === 'time' ? fmtDuration(s.amount * 1000) : `${s.amount} reps`}</span>
          <span className="w-16 text-right text-[0.625rem] tabular-nums text-dim">+{int(s.kcal)} kcal</span>
          <button
            type="button"
            aria-label={armed === s.id ? 'Confirmar borrado' : 'Borrar serie'}
            onClick={() => (armed === s.id ? (deleteSet(s.id), setArmed(null)) : setArmed(s.id))}
            className={`h-11 min-w-11 border px-2 text-[0.625rem] font-bold uppercase ${armed === s.id ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}
          >
            {armed === s.id ? 'Borrar' : '✕'}
          </button>
        </li>
      ))}
    </ul>
  );
}

/** Plan series × reps del ejercicio elegido, con cada serie de hoy como casilla. */
function PlanBar({ ex, prog, best, intensity }: { ex: Exercise; prog: SetProgress; best: { amount: number; date: string } | null; intensity: Intensity }) {
  const plan = useStore(settingsStore).setPlan;
  const t = prog.target;
  const time = EXERCISES[ex].mode === 'time';
  const unit = time ? 's' : '';
  const n = Math.max(t.sets, prog.done.length);
  const adj = (f: 'sets' | 'reps', d: 1 | -1) => setSetting('setPlan', adjustTarget(plan, ex, f, d));
  return (
    <section className="border border-line p-3" data-setplan={prog.complete ? 'done' : 'open'}>
      <div className="flex items-center justify-between gap-2">
        <h3 className="hud-caption">
          Plan
          {INTENSITY[intensity].setDelta !== 0 && (
            <span className={intensity === 'assault' ? 'text-alert' : 'text-active'} data-intensity={intensity}>
              {' '}
              · {INTENSITY[intensity].label} {INTENSITY[intensity].setDelta > 0 ? '+1' : '−1'}
            </span>
          )}
        </h3>
        <div className="flex items-center gap-1 text-sm font-bold tabular-nums">
          <PlanStep label="Menos series" onClick={() => adj('sets', -1)}>−</PlanStep>
          <span aria-label={`${t.sets} series`}>{t.sets}</span>
          <PlanStep label="Más series" onClick={() => adj('sets', 1)}>+</PlanStep>
          <span className="px-1 text-dim">×</span>
          <PlanStep label={time ? 'Menos segundos' : 'Menos reps'} onClick={() => adj('reps', -1)}>−</PlanStep>
          <span aria-label={`${t.reps} ${time ? 'segundos' : 'repeticiones'}`}>
            {t.reps}
            {unit}
          </span>
          <PlanStep label={time ? 'Más segundos' : 'Más reps'} onClick={() => adj('reps', 1)}>+</PlanStep>
        </div>
      </div>
      <ol className="mt-2 flex flex-wrap gap-1.5" aria-label="Series de hoy">
        {Array.from({ length: n }, (_, i) => {
          const a = prog.done[i];
          const hit = a !== undefined && a >= t.reps;
          return (
            <li
              key={i}
              className={`flex h-10 min-w-10 items-center justify-center border px-1.5 text-xs font-bold tabular-nums ${a === undefined ? 'border-line text-dim' : hit ? 'border-ok text-ok' : 'border-active text-active'}`}
              aria-label={a === undefined ? `Serie ${i + 1} pendiente` : `Serie ${i + 1}: ${a}${time ? ' segundos' : ' reps'}${hit ? '' : ', bajo el objetivo'}`}
            >
              {a === undefined ? i + 1 : `${a}${unit}`}
            </li>
          );
        })}
      </ol>
      <p className="mt-2 flex justify-between text-[0.625rem] uppercase tracking-[0.15em]">
        <span className={prog.complete ? 'font-bold text-ok' : 'text-ink'}>
          {prog.complete
            ? `✔ Plan cumplido · ${prog.hit}/${t.sets}`
            : prog.nextN > t.sets
              ? `Serie extra · faltan ${t.sets - prog.hit} de ${t.reps}${unit}`
              : `Serie ${prog.nextN}/${t.sets} · objetivo ${t.reps}${unit}`}
        </span>
        <span className="text-dim" data-best>
          {best ? `Récord ${best.amount}${unit} · ${fmtDay(best.date)}` : 'Sin récord'}
        </span>
      </p>
    </section>
  );
}

function PlanStep({ label, onClick, children }: { label: string; onClick: () => void; children: string }) {
  return (
    <button type="button" aria-label={label} onClick={onClick} className="h-11 w-11 border border-line text-ink active:bg-void">
      {children}
    </button>
  );
}
