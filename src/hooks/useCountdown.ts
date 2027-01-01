import { useEffect, useRef, useState } from 'react';
import { useGymStore } from '../store/gym';
import { VIBRATION_TIME_UP, vibrate } from '../utils/haptics';
import { getCardioCue, getRestCue, phrases, speak } from '../utils/voice';
import { remainingSeconds } from '../utils/workout';

const TICK_MS = 250;

/**
 * Lleva las cuentas atrás (descanso y cardio): avisos y paso al estado siguiente.
 * Se monta una sola vez en la raíz para que funcione aunque se consulte otra pantalla.
 */
export function useCountdownTicker(): void {
  const kind = useGymStore(({ active }) =>
    active?.rest ? 'rest' : active?.cardio ? 'cardio' : null,
  );
  const previous = useRef(0);

  useEffect(() => {
    if (!kind) return;
    const read = () => {
      const countdown = useGymStore.getState().active?.[kind];
      if (!countdown) return null;
      return { seconds: remainingSeconds(countdown.endsAt, Date.now()), total: countdown.totalSeconds };
    };
    previous.current = read()?.seconds ?? 0;

    const tick = () => {
      const current = read();
      if (!current) return;
      const { seconds, total } = current;
      const cue =
        kind === 'rest'
          ? getRestCue(previous.current, seconds)
          : getCardioCue(previous.current, seconds, total);
      previous.current = seconds;
      if (cue === 'ten') speak(phrases.tenSecondsLeft());
      if (cue === 'five') speak(phrases.lastFiveSeconds());
      if (cue === 'half') speak(phrases.cardioHalf());
      if (cue === 'minute') speak(phrases.cardioLastMinute());
      // También cubre reabrir la app con la cuenta ya vencida.
      if (seconds > 0) return;
      const { settings, endRest, completeSet } = useGymStore.getState();
      if (settings.vibration) vibrate(VIBRATION_TIME_UP);
      if (kind === 'rest') endRest();
      else completeSet();
    };
    const timer = setInterval(tick, TICK_MS);
    return () => clearInterval(timer);
  }, [kind]);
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
