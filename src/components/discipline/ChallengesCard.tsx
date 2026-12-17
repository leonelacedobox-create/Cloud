import { HudFrame } from '@/components/hud/HudFrame';
import { daysLeftInWeek, type ChallengeProgress } from '@/core/challenges/challenges';
import { dayKey } from '@/core/time/dates';
import { useChallenges } from '@/state/challenges';
import { dec, int, num } from '@/core/format/number';

const fmt = (c: ChallengeProgress, v: number) => (c.unit === 'km' ? dec(v) : int(Math.floor(v)));

/** Desafíos automáticos de la semana (lunes→domingo). */
export function ChallengesCard() {
  const w = useChallenges();
  if (!w) return null;
  const today = dayKey();
  const left = daysLeftInWeek(w.weekStart, today);
  const done = w.current.filter((c) => c.done).length;
  const prevDone = w.previous?.filter((c) => c.done).length ?? null;
  const accent = done === w.current.length ? 'ok' : left <= 2 && done < 2 ? 'alert' : 'active';

  return (
    <HudFrame label={`Desafíos semanales · ${done}/${w.current.length}`} accent={accent}>
      <p className="mb-3 text-xs uppercase tracking-[0.15em] text-dim">
        Cierra el domingo · {left === 1 ? 'último día' : `quedan ${left} días`}
      </p>
      <ul className="flex flex-col gap-3">
        {w.current.map((c) => (
          <li key={c.kind}>
            <div className="flex items-baseline justify-between gap-2">
              <span className={`text-[0.6875rem] font-bold uppercase tracking-[0.1em] ${c.done ? 'text-ok' : 'text-ink'}`}>
                {c.done ? '✔ ' : ''}
                {c.title}
              </span>
              <span className="shrink-0 text-[0.625rem] tabular-nums text-dim">
                {fmt(c, c.value)}/{num(c.target)} {c.unit}
              </span>
            </div>
            <div className="mt-1 h-1.5 bg-line">
              <div className={`bar-fill h-full ${c.done ? 'bg-ok' : 'bg-active'}`} style={{ width: `${c.frac * 100}%` }} />
            </div>
          </li>
        ))}
      </ul>
      {done === w.current.length && <p className="mt-3 text-center text-xs font-black uppercase tracking-[0.3em] text-ok">Semana dominada</p>}
      {w.previous && prevDone !== null && (
        <p className={`mt-3 border-t border-line pt-3 text-xs font-semibold uppercase tracking-[0.15em] ${prevDone === w.previous.length ? 'text-ok' : 'text-alert'}`}>
          Semana pasada: {prevDone}/{w.previous.length}
          {prevDone < w.previous.length ? ` · fallaste: ${w.previous.filter((c) => !c.done).map((c) => c.title.toLowerCase()).join(' · ')}` : ' · cumplida'}
        </p>
      )}
    </HudFrame>
  );
}
