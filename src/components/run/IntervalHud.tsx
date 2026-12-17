import { useEffect, useRef } from 'react';
import { beep } from '@/core/audio/beep';
import { say, vibrate } from '@/core/audio/speech';
import { fmtDuration } from '@/core/run/format';
import { intervalPhase, type IntervalCfg } from '@/core/run/intervals';
import { settingsStore } from '@/state/settings';

/** Timer agresivo de intervalos. Cambia de color y avisa en cada transición. */
export function IntervalHud({ cfg, elapsedMs }: { cfg: IntervalCfg; elapsedMs: number }) {
  const ph = intervalPhase(cfg, elapsedMs);
  const key = `${ph.phase}-${ph.round}`;
  const last = useRef(key);
  const warned = useRef('');

  useEffect(() => {
    if (last.current === key) return;
    last.current = key;
    const st = settingsStore.get();
    if (ph.phase === 'work') {
      if (st.beep) beep(1318, 180, 2);
      if (st.vibrate) vibrate([400, 100, 400]);
      if (st.voice) say(`Ronda ${ph.round}. ¡Corré al máximo!`);
    } else if (ph.phase === 'rest') {
      if (st.beep) beep(660, 300, 1);
      if (st.vibrate) vibrate(300);
      if (st.voice) say('Caminá. Recuperá.');
    } else {
      if (st.beep) beep(1568, 150, 4);
      if (st.vibrate) vibrate([300, 100, 300, 100, 600]);
      if (st.voice) say('Intervalos completos. Finalizá la sesión.');
    }
  }, [key, ph.phase, ph.round]);

  // Cuenta regresiva de 3 pitidos antes de cada cambio.
  const s = Math.ceil(ph.remainingMs / 1000);
  useEffect(() => {
    if (ph.phase === 'done' || s > 3 || s < 1) return;
    const k = `${key}-${s}`;
    if (warned.current === k) return;
    warned.current = k;
    if (settingsStore.get().beep) beep(880, 60, 1);
  }, [s, key, ph.phase]);

  const work = ph.phase === 'work';
  const done = ph.phase === 'done';
  const bg = done ? 'bg-ok text-void' : work ? 'bg-alert text-void' : 'bg-panel text-ok border border-ok';
  return (
    <section className={`shrink-0 p-3 ${bg}`} aria-live="polite">
      <div className="flex items-baseline justify-between">
        <span className="text-3xl font-black uppercase tracking-[0.15em]">{done ? 'Completo' : work ? '¡Corré!' : 'Caminá'}</span>
        <span className="text-sm font-bold tabular-nums">
          {ph.round}/{cfg.rounds}
        </span>
      </div>
      {!done && (
        <>
          <p className="text-[clamp(3rem,11dvh,6rem)] font-bold leading-none tabular-nums">{fmtDuration(ph.remainingMs + 999)}</p>
          <div className="mt-2 h-2 bg-void/30">
            <div className={`h-full ${work ? 'bg-void' : 'bg-ok'}`} style={{ width: `${(1 - ph.remainingMs / ph.phaseMs) * 100}%` }} />
          </div>
        </>
      )}
    </section>
  );
}
