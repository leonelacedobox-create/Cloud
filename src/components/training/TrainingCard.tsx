import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { unlockAudio } from '@/core/audio/beep';
import { ROUTINE_IDS, ROUTINES } from '@/core/training/routines';
import { buildTimeline } from '@/core/training/timeline';
import { KIND_LABEL, workoutDay, WORKOUT_MIN_MIN, type Workout } from '@/core/training/workout';
import { dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { elapsedOf, routineStore, startRoutine } from '@/state/routine';
import { showRoutine } from '@/state/sheets';
import { deleteWorkout, workoutsStore } from '@/state/workouts';
import { settingsStore } from '@/state/settings';
import { hiitLabel, hiitSummary } from '@/core/training/hiit';
import { HiitSheet } from './HiitSheet';
import { ActiveRestSheet } from './ActiveRestSheet';
import { activeRestCredit, restQuota } from '@/core/training/activeRest';

/** Rutinas guiadas sin equipo y temporizador HIIT. 10 min cuentan como día entrenado. */
export function TrainingCard({ kg }: { kg: number }) {
  const list = useStore(workoutsStore);
  const session = useStore(routineStore);
  const today = dayKey();
  const d = workoutDay(list, today);
  const valid = d.trainMin >= WORKOUT_MIN_MIN;
  const todays = list.filter((w) => w.date === today);
  const [hiit, setHiit] = useState(false);
  const [rest, setRest] = useState(false);
  const restLeft = restQuota(list, today).left > 0;
  const restToday = activeRestCredit(list, today);
  const hiitCfg = useStore(settingsStore).hiit;

  const start = (id: (typeof ROUTINE_IDS)[number]) => {
    unlockAudio();
    const r = ROUTINES[id];
    startRoutine({ kind: 'express', label: r.label, steps: r.steps, kg });
    showRoutine();
  };

  return (
    <HudFrame label="Rutinas y HIIT · hoy" accent={valid ? 'ok' : session ? 'active' : d.n ? 'active' : 'line'}>
      {session ? (
        <Running />
      ) : (
        <div className="grid grid-cols-2 gap-2" data-routines>
          {ROUTINE_IDS.map((id) => {
            const r = ROUTINES[id];
            const min = Math.round(buildTimeline(r.steps).totalMs / 60_000);
            return (
              <button key={id} type="button" onClick={() => start(id)} className="flex min-h-20 flex-col items-start justify-center border border-active px-3 py-2 text-left active:bg-active/15">
                <span className="text-sm font-black uppercase tracking-[0.1em] text-active">
                  {r.label} <span className="tabular-nums text-ink">· {min}′</span>
                </span>
                <span className="mt-1 text-[0.625rem] leading-snug text-dim">{r.detail}</span>
              </button>
            );
          })}
          <button type="button" onClick={() => setRest(true)} className="col-span-2 flex min-h-12 items-center justify-between border border-line px-3 text-left active:bg-void" data-rest-open>
            <span className="text-xs font-black uppercase tracking-[0.1em] text-ink">Descanso activo</span>
            <span className={`text-[0.625rem] uppercase tracking-[0.15em] ${restLeft ? 'text-ok' : 'text-dim'}`}>{restLeft ? 'Cupo semanal libre ›' : 'Cupo usado ›'}</span>
          </button>
          <button type="button" onClick={() => setHiit(true)} className="col-span-2 flex min-h-14 items-center justify-between border border-line px-3 text-left active:bg-void" data-hiit-open>
            <span className="text-sm font-black uppercase tracking-[0.1em] text-ink">Temporizador HIIT</span>
            <span className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">
              {hiitLabel(hiitCfg)} · {Math.round(hiitSummary(hiitCfg, kg).totalS / 60)}′ ›
            </span>
          </button>
        </div>
      )}
      <HiitSheet open={hiit} onClose={() => setHiit(false)} kg={kg} />
      <ActiveRestSheet open={rest} onClose={() => setRest(false)} kg={kg} />
      <div className="mt-3 flex justify-between text-[0.625rem] uppercase tracking-[0.15em]">
        <span className={valid || restToday ? 'font-bold text-ok' : 'text-dim'} data-training-state>
          {valid ? '✔ Cuenta como entrenamiento' : restToday ? '✔ Descanso activo: día salvado' : `${WORKOUT_MIN_MIN} min de rutina = día entrenado`}
        </span>
        <span className="tabular-nums text-ink">
          {Math.floor(d.trainMin)}/{WORKOUT_MIN_MIN} min · +{Math.round(d.kcal)} kcal
        </span>
      </div>
      <div className="mt-1 h-1.5 bg-line" aria-hidden>
        <div className={`bar-fill h-full ${valid ? 'bg-ok' : 'bg-active'}`} style={{ width: `${Math.min(1, d.trainMin / WORKOUT_MIN_MIN) * 100}%` }} />
      </div>
      {todays.length > 0 && <TodayList items={todays} />}
    </HudFrame>
  );
}

function Running() {
  const s = useStore(routineStore);
  const now = useNow(1000);
  if (!s) return null;
  const total = buildTimeline(s.steps).totalMs;
  const left = Math.max(0, total - elapsedOf(s, now.getTime()));
  return (
    <button type="button" onClick={showRoutine} className="flex min-h-14 w-full items-center justify-between border border-active bg-active/10 px-3 text-left" data-routine-running>
      <span className="text-xs font-black uppercase tracking-[0.15em] text-active">
        {s.pausedAt !== null ? '❚❚ En pausa' : '● En curso'} · {s.label}
      </span>
      <span className="text-sm font-bold tabular-nums text-ink">Faltan {fmtDuration(left + 999)}</span>
    </button>
  );
}

function TodayList({ items }: { items: readonly Workout[] }) {
  const [armed, setArmed] = useState<string | null>(null);
  return (
    <ul className="mt-3 border-t border-line">
      {[...items].reverse().map((w) => (
        <li key={w.id} className="flex min-h-11 items-center gap-2 border-b border-line py-1 last:border-b-0">
          <span className="flex-1 text-xs font-bold uppercase tracking-[0.1em]">
            {w.label}
            <span className="ml-1 font-normal text-dim">· {KIND_LABEL[w.kind]}{w.partial ? ' · cortada' : ''}</span>
          </span>
          <span className="text-sm font-bold tabular-nums">{fmtDuration(w.totalS * 1000)}</span>
          <span className="w-14 text-right text-[0.625rem] tabular-nums text-dim">+{Math.round(w.kcal)} kcal</span>
          <button
            type="button"
            aria-label={armed === w.id ? 'Confirmar borrado' : `Borrar ${w.label}`}
            onClick={() => (armed === w.id ? (deleteWorkout(w.id), setArmed(null)) : setArmed(w.id))}
            className={`h-9 min-w-9 border px-2 text-[0.625rem] font-bold uppercase ${armed === w.id ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}
          >
            {armed === w.id ? 'Borrar' : '✕'}
          </button>
        </li>
      ))}
    </ul>
  );
}
