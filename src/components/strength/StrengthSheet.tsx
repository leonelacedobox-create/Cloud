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
import { haptic } from '@/state/feedback';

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

const PLANK_TARGETS = [30, 60, 90, 120] as const;

function Console({ kg }: { kg: number }) {
  const [ex, setEx] = useState<Exercise>('pushups');
  const [restUntil, setRestUntil] = useState<number | null>(null);
  const sets = useStore(strengthStore);
  const today = dayKey();
  const day = strengthDay(sets, today);
  const def = EXERCISES[ex];

  const done = (amount: number) => {
    if (logSet(ex, amount, kg)) {
      haptic(60);
      setRestUntil(Date.now() + REST_S * 1000);
      const after = day.eq + repEquivalent(ex, amount);
      if (day.eq < STRENGTH_MIN_EQ && after >= STRENGTH_MIN_EQ)
        notify({ tone: 'ok', title: 'Fuerza: día entrenado', body: `${Math.round(after)} reps equivalentes. Cuenta para la racha.` });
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

      {restUntil && <Rest until={restUntil} onEnd={() => setRestUntil(null)} />}

      {def.mode === 'reps' ? <RepCounter key={ex} ex={ex} onDone={done} /> : <PlankTimer onDone={done} />}

      <section className="border-t border-line pt-3">
        <div className="mb-2 flex items-baseline justify-between">
          <h3 className="hud-caption">Hoy · {day.sets} series</h3>
          <span className={`text-[0.625rem] font-bold uppercase tracking-[0.15em] ${day.valid ? 'text-ok' : 'text-active'}`}>
            {Math.round(day.eq)}/{STRENGTH_MIN_EQ} eq · +{Math.round(day.kcal)} kcal
          </span>
        </div>
        <TodaySets sets={sets.filter((s) => s.date === today)} />
      </section>
    </div>
  );
}

function RepCounter({ ex, onDone }: { ex: Exercise; onDone: (n: number) => void }) {
  const [n, setN] = useState(0);
  const add = (d: number) => {
    unlockAudio();
    setN((v) => Math.max(0, Math.min(500, v + d)));
    if (d > 0) haptic(15);
  };
  return (
    <div className="flex flex-col gap-2">
      <button
        type="button"
        onClick={() => add(1)}
        aria-label={`Sumar 1 ${EXERCISES[ex].label}. Total ${n}`}
        className="flex h-48 flex-col items-center justify-center border-2 border-active bg-void active:bg-active/15"
      >
        <span className="text-8xl font-black leading-none tabular-nums text-active">{n}</span>
        <span className="mt-2 hud-label">Tocá para sumar · {EXERCISES[ex].label}</span>
      </button>
      <div className="grid grid-cols-4 gap-2">
        <Small onClick={() => add(-1)} label="−1" />
        <Small onClick={() => add(5)} label="+5" />
        <Small onClick={() => add(10)} label="+10" />
        <Small onClick={() => setN(0)} label="0" />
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

function PlankTimer({ onDone }: { onDone: (secs: number) => void }) {
  const [target, setTarget] = useState<number>(60);
  const [start, setStart] = useState<number | null>(null);
  const now = useNow(start ? 200 : 60_000);
  const hit = useRef(false);
  const ms = start ? now.getTime() - start : 0;
  const secs = Math.floor(ms / 1000);

  useEffect(() => {
    if (start && !hit.current && secs >= target) {
      hit.current = true;
      beep(1320, 180, 3, 100);
      haptic([200, 100, 200]);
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
      <div className="grid grid-cols-4 gap-1.5" role="radiogroup" aria-label="Objetivo de plancha">
        {PLANK_TARGETS.map((t) => (
          <button
            key={t}
            type="button"
            role="radio"
            aria-checked={t === target}
            disabled={!!start}
            onClick={() => setTarget(t)}
            className={`min-h-10 border text-[0.6875rem] font-bold tabular-nums ${t === target ? 'border-ink text-ink' : 'border-line text-dim'}`}
          >
            {t}s
          </button>
        ))}
      </div>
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
    haptic([150, 80, 150]);
    onEnd();
  }, [ended, onEnd]);
  return (
    <div className="flex items-center justify-between border border-water-lite bg-water-lite/10 px-3 py-2" role="timer">
      <span className="text-[0.625rem] font-bold uppercase tracking-[0.2em] text-water-lite">Descanso</span>
      <span className="text-2xl font-black tabular-nums text-water-lite">{fmtDuration(left + 999)}</span>
      <button type="button" onClick={onEnd} className="min-h-9 border border-line px-2 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
        Saltar
      </button>
    </div>
  );
}

function Small({ onClick, label }: { onClick: () => void; label: string }) {
  return (
    <button type="button" onClick={onClick} className="min-h-12 border border-line text-sm font-bold tabular-nums text-ink active:bg-void">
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
          <span className="w-16 text-right text-[0.625rem] tabular-nums text-dim">+{Math.round(s.kcal)} kcal</span>
          <button
            type="button"
            aria-label={armed === s.id ? 'Confirmar borrado' : 'Borrar serie'}
            onClick={() => (armed === s.id ? (deleteSet(s.id), setArmed(null)) : setArmed(s.id))}
            className={`h-9 min-w-9 border px-2 text-[0.625rem] font-bold uppercase ${armed === s.id ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}
          >
            {armed === s.id ? 'Borrar' : '✕'}
          </button>
        </li>
      ))}
    </ul>
  );
}
