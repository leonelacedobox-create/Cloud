import { useEffect, useRef } from 'react';
import { beep } from '@/core/audio/beep';
import { say, vibrate } from '@/core/audio/speech';
import { fmtDuration, fmtKm } from '@/core/run/format';
import { fmtGoal, goalProgress, type Goal } from '@/core/run/goal';
import { settingsStore } from '@/state/settings';

function fmtRemaining(g: Goal, rem: number): string {
  if (g.type === 'distance') return `${fmtKm(rem)} KM`;
  if (g.type === 'time') return fmtDuration(rem);
  return `${Math.ceil(rem)} KCAL`;
}

/** Cuánto falta para liquidar la sesión. Avisa una sola vez al cumplirla. */
export function GoalProgressBar({ goal, distanceM, elapsedMs, kcal }: { goal: Goal; distanceM: number; elapsedMs: number; kcal: number }) {
  const p = goalProgress(goal, distanceM, elapsedMs, kcal);
  const announced = useRef(p.done);

  useEffect(() => {
    if (!p.done || announced.current) return;
    announced.current = true;
    const st = settingsStore.get();
    if (st.beep) beep(1318, 160, 3);
    if (st.vibrate) vibrate([300, 100, 300, 100, 300]);
    if (st.voice) say('Meta liquidada. Si te queda aire, seguí.');
  }, [p.done]);

  return (
    <div className="mt-2">
      <div className="flex items-baseline justify-between text-[0.625rem] font-bold uppercase tracking-[0.2em]">
        <span className={p.done ? 'text-ok' : 'text-dim'}>{p.done ? '✔ Meta liquidada' : `Meta ${fmtGoal(goal)}`}</span>
        <span className={p.done ? 'text-ok' : 'text-active'}>{p.done ? `${Math.round(p.fraction * 100)}%` : `Faltan ${fmtRemaining(goal, p.remaining)}`}</span>
      </div>
      <div className="mt-1 h-3 border border-line bg-void" role="progressbar" aria-label="Progreso de la meta de carrera" aria-valuenow={Math.round(Math.min(1, p.fraction) * 100)} aria-valuemin={0} aria-valuemax={100}>
        <div className={`h-full transition-[width] duration-500 ${p.done ? 'bg-ok' : 'bg-active'}`} style={{ width: `${Math.min(1, p.fraction) * 100}%` }} />
      </div>
    </div>
  );
}
