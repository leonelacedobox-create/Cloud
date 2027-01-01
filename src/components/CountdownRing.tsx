import { useRemainingSeconds } from '../hooks/useCountdown';
import type { Countdown } from '../types/gym';

const RADIUS = 92;
const CIRCUMFERENCE = 2 * Math.PI * RADIUS;

const clock = (seconds: number) =>
  `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

interface CountdownRingProps {
  label: string;
  countdown: Countdown;
}

/** Cuenta atrás circular. */
export function CountdownRing({ label, countdown }: CountdownRingProps) {
  const seconds = useRemainingSeconds(countdown.endsAt);
  const ending = seconds <= 10;
  return (
    <div className="relative aspect-square w-[min(15rem,34dvh)]">
      <svg viewBox="0 0 208 208" className="-rotate-90" aria-hidden="true">
        <circle
          cx={104}
          cy={104}
          r={RADIUS}
          fill="none"
          strokeWidth={14}
          className="stroke-slate-800"
        />
        <circle
          cx={104}
          cy={104}
          r={RADIUS}
          fill="none"
          strokeWidth={14}
          strokeLinecap="round"
          strokeDasharray={CIRCUMFERENCE}
          strokeDashoffset={CIRCUMFERENCE * (1 - seconds / countdown.totalSeconds)}
          className={`transition-[stroke-dashoffset] duration-300 ease-linear ${ending ? 'stroke-amber-400' : 'stroke-cyan-400'}`}
        />
      </svg>
      <div className="absolute inset-0 flex flex-col items-center justify-center">
        <span className="text-slate-400">{label}</span>
        <span
          role="timer"
          className={`text-[min(3.75rem,9dvh)] leading-none font-black tabular-nums ${ending ? 'text-amber-300' : ''}`}
        >
          {clock(seconds)}
        </span>
      </div>
    </div>
  );
}
