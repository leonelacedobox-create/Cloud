import { useEffect, useRef, useState } from 'react';
import { useGymStore } from '../store/gym';
import { getRestCue, phrases, speak } from '../utils/voice';
import { remainingSeconds } from '../utils/workout';

const TICK_MS = 250;

/**
 * Lleva el descanso: avisos por voz y paso a la siguiente serie. Se monta una
 * sola vez en la raíz para que funcione aunque se consulte otra pantalla.
 */
export function useRestTicker(): void {
  const resting = useGymStore((state) => Boolean(state.active?.rest));
  const previous = useRef(0);

  useEffect(() => {
    if (!resting) return;
    const read = () => {
      const rest = useGymStore.getState().active?.rest;
      return rest ? remainingSeconds(rest.endsAt, Date.now()) : null;
    };
    previous.current = read() ?? 0;

    const tick = () => {
      const current = read();
      if (current === null) return;
      const cue = getRestCue(previous.current, current);
      previous.current = current;
      if (cue === 'ten') speak(phrases.tenSecondsLeft());
      if (cue === 'five') speak(phrases.lastFiveSeconds());
      // También cubre reabrir la app con el descanso ya vencido.
      if (current <= 0) useGymStore.getState().endRest();
    };
    const timer = setInterval(tick, TICK_MS);
    return () => clearInterval(timer);
  }, [resting]);
}

/** Segundos restantes, para mostrarlos. */
export function useRemainingSeconds(endsAt: number): number {
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), TICK_MS);
    return () => clearInterval(timer);
  }, []);
  return remainingSeconds(endsAt, now);
}
