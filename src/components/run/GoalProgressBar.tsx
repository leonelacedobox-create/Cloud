import { buzz } from '@/state/feedback';
import { useEffect, useRef } from 'react';
import { beep } from '@/core/audio/beep';
import { say } from '@/core/audio/speech';
import { fmtDuration, fmtKm } from '@/core/run/format';
import { crossedMark, markPhrase, onKm } from '@/core/run/countdown';
import { fmtGoal, goalProgress, type Goal } from '@/core/run/goal';
import { settingsStore } from '@/state/settings';
import { phrasesStore, poolFor } from '@/state/phrases';
import { pickPhrase } from '@/core/phrases/phrases';
import { pct } from '@/core/format/number';

function fmtRemaining(g: Goal, rem: number): string {
  if (g.type === 'distance') return `${fmtKm(rem)} KM`;
  if (g.type === 'time') return fmtDuration(rem);
  return `${Math.ceil(rem)} KCAL`;
}

/** Cuánto falta para liquidar la sesión. Avisa una sola vez al cumplirla. */
export function GoalProgressBar({ goal, distanceM, elapsedMs, kcal, pctOnly = false }: { goal: Goal; distanceM: number; elapsedMs: number; kcal: number; pctOnly?: boolean }) {
  const p = goalProgress(goal, distanceM, elapsedMs, kcal);
  const announced = useRef(p.done);
  const prevRem = useRef(p.remaining);

  // Cuenta regresiva en voz: 1 km, 500, 200 y 100 m (sólo metas de distancia).
  useEffect(() => {
    if (goal.type !== 'distance') return;
    const m = crossedMark(prevRem.current, p.remaining, goal.value);
    prevRem.current = p.remaining;
    if (m === null || onKm(goal.value, m)) return; // ésa la dice el aviso por km
    const st = settingsStore.get();
    if (st.beep) beep(988, 120, m <= 200 ? 2 : 1);
    buzz(m <= 200 ? 'goalFinal' : 'goalMark');
    if (st.voice) say(markPhrase(m));
  }, [goal, p.remaining]);

  useEffect(() => {
    if (!p.done || announced.current) return;
    announced.current = true;
    const st = settingsStore.get();
    if (st.beep) beep(1318, 160, 3);
    buzz('goalDone');
    if (st.voice) say(pickPhrase(poolFor(phrasesStore.get(), 'goal'), Date.now() / 1000));
  }, [p.done]);

  return (
    <div className="mt-2">
      <div className="flex items-baseline justify-between text-[0.625rem] font-bold uppercase tracking-[0.2em]">
        <span className={p.done ? 'text-ok' : 'text-dim'}>{p.done ? '✔ Meta liquidada' : `Meta ${fmtGoal(goal)}`}</span>
        <span className={p.done ? 'text-ok' : 'text-active'}>{p.done || pctOnly ? `${pct(p.fraction * 100)}` : `Faltan ${fmtRemaining(goal, p.remaining)}`}</span>
      </div>
      <div className="mt-1 h-3 border border-line bg-void" role="progressbar" aria-label="Progreso de la meta de carrera" aria-valuenow={Math.round(Math.min(1, p.fraction) * 100)} aria-valuemin={0} aria-valuemax={100}>
        <div className={`h-full transition-[width] duration-500 ${p.done ? 'bg-ok' : 'bg-active'}`} style={{ width: `${Math.min(1, p.fraction) * 100}%` }} />
      </div>
    </div>
  );
}
