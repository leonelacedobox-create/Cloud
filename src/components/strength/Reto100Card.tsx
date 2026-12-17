import { useEffect } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { useStore } from '@/core/storage/persisted';
import { EXERCISES } from '@/core/strength/strength';
import { RETO_TARGET, retoExercises, retoExpected, retoReps, retoStreak, retoWeek, type RetoMode } from '@/core/strength/reto100';
import { dayKey, fmtDay } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { buzz } from '@/state/feedback';
import { notify } from '@/state/notify';
import { setSetting, settingsStore } from '@/state/settings';
import { logSet, strengthStore } from '@/state/strength';

const MODES = [
  { value: 'pushups', label: 'Flex.' },
  { value: 'squats', label: 'Sent.' },
  { value: 'both', label: 'Ambas' },
] as const satisfies readonly { value: RetoMode; label: string }[];

const DOT = { done: 'bg-ok border-ok', partial: 'bg-active/40 border-active', none: 'bg-alert/30 border-alert', off: 'border-line' } as const;
const DOT_TXT = { done: 'cumplido', partial: 'a medias', none: 'sin hacer', off: 'antes del reto' } as const;

/** Reto diario: 100 flexiones y/o 100 sentadillas, en las series que hagan falta. */
export function Reto100Card({ kg }: { kg: number }) {
  const sets = useStore(strengthStore);
  const { reto, retoFrom } = useStore(settingsStore);
  const now = useNow(60_000);
  const today = dayKey(now);
  useEffect(() => {
    if (!retoFrom) setSetting('retoFrom', today);
  }, [retoFrom, today]);
  const from = retoFrom ?? today;
  const reps = retoReps(sets, today);
  const exs = retoExercises(reto);
  const st = retoStreak(sets, today, reto, from);
  const expected = retoExpected(now);
  const worst = Math.min(...exs.map((ex) => reps[ex as 'pushups' | 'squats']));
  const behind = !st.todayDone && worst < expected;

  const add = (ex: 'pushups' | 'squats', n: number) => {
    const before = reps[ex];
    if (!logSet(ex, n, kg)) return;
    buzz('setDone');
    if (before < RETO_TARGET && before + n >= RETO_TARGET) notify({ tone: 'ok', title: `Reto 100: ${EXERCISES[ex].label}`, body: `${before + n} hoy. Cumplido.` });
  };

  return (
    <HudFrame label="Reto 100 · hoy" accent={st.todayDone ? 'ok' : behind ? 'alert' : 'active'}>
      <div className="mb-3 flex items-center justify-between gap-2">
        <Segmented label="Ejercicio del reto" value={reto} options={MODES} onChange={(v) => setSetting('reto', v)} />
        <span className="text-right text-[0.625rem] uppercase tracking-[0.15em] text-dim" data-reto-streak>
          Racha <b className={`text-sm tabular-nums ${st.current ? 'text-ok' : 'text-ink'}`}>{st.current}</b> · mejor {st.best}
        </span>
      </div>
      <ul className="flex flex-col gap-3">
        {exs.map((ex) => {
          const e = ex as 'pushups' | 'squats';
          const v = reps[e];
          const ok = v >= RETO_TARGET;
          return (
            <li key={e} data-reto={e}>
              <div className="flex items-baseline justify-between">
                <span className="hud-caption">{EXERCISES[e].label}</span>
                <span className={`text-2xl font-black tabular-nums ${ok ? 'text-ok' : v < expected ? 'text-alert' : 'text-active'}`}>
                  {v}
                  <span className="text-sm text-dim">/{RETO_TARGET}</span>
                </span>
              </div>
              <div className="mt-1 h-2 bg-line" aria-hidden>
                <div className={`bar-fill h-full ${ok ? 'bg-ok' : 'bg-active'}`} style={{ width: `${Math.min(1, v / RETO_TARGET) * 100}%` }} />
              </div>
              {!ok && (
                <div className="mt-2 grid grid-cols-3 gap-2">
                  {[10, 20, RETO_TARGET - v].filter((n, i, a) => n > 0 && a.indexOf(n) === i).map((n) => (
                    <button key={n} type="button" onClick={() => add(e, n)} aria-label={`Sumar ${n} ${EXERCISES[e].label.toLowerCase()}`} className="min-h-11 border border-line text-xs font-bold tabular-nums text-ink active:bg-void">
                      {n === RETO_TARGET - v ? `Las ${n} que faltan` : `+${n}`}
                    </button>
                  ))}
                </div>
              )}
            </li>
          );
        })}
      </ul>
      <p className={`mt-3 text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${st.todayDone ? 'text-ok' : behind ? 'text-alert' : 'text-dim'}`} data-reto-pace>
        {st.todayDone ? '✔ Reto cumplido hoy.' : behind ? `Atrasado: a esta hora tendrías que llevar ${expected}.` : `En ritmo: a esta hora, ${expected} mínimo.`}
      </p>
      <ol className="mt-2 grid grid-cols-7 gap-1" aria-label="Últimos 7 días">
        {retoWeek(sets, today, reto, from).map((d) => (
          <li key={d.day} className={`h-3 border ${DOT[d.status]}`} title={`${fmtDay(d.day)}: ${DOT_TXT[d.status]}`}>
            <span className="sr-only">
              {fmtDay(d.day)}: {DOT_TXT[d.status]}
            </span>
          </li>
        ))}
      </ol>
    </HudFrame>
  );
}
