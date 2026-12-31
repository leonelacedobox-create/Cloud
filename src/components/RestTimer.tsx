import { SkipForward } from 'lucide-react';
import { useRemainingSeconds } from '../hooks/useRest';
import { useGymStore } from '../store/gym';
import type { ActiveWorkout } from '../types/gym';

const RADIUS = 92;
const CIRCUMFERENCE = 2 * Math.PI * RADIUS;

const clock = (seconds: number) =>
  `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

/** Cuenta atrás circular con botones grandes. */
export function RestTimer({ rest }: { rest: NonNullable<ActiveWorkout['rest']> }) {
  const extendRest = useGymStore((state) => state.extendRest);
  const endRest = useGymStore((state) => state.endRest);
  const seconds = useRemainingSeconds(rest.endsAt);
  const ending = seconds <= 10;

  return (
    <div className="flex flex-1 flex-col items-center justify-evenly gap-3">
      <div className="relative aspect-square w-[min(15rem,34dvh)]">
        <svg viewBox="0 0 208 208" className="-rotate-90" aria-hidden="true">
          <circle cx={104} cy={104} r={RADIUS} fill="none" strokeWidth={14} className="stroke-slate-800" />
          <circle
            cx={104}
            cy={104}
            r={RADIUS}
            fill="none"
            strokeWidth={14}
            strokeLinecap="round"
            strokeDasharray={CIRCUMFERENCE}
            strokeDashoffset={CIRCUMFERENCE * (1 - seconds / rest.totalSeconds)}
            className={`transition-[stroke-dashoffset] duration-300 ease-linear ${ending ? 'stroke-amber-400' : 'stroke-cyan-400'}`}
          />
        </svg>
        <div className="absolute inset-0 flex flex-col items-center justify-center">
          <span className="text-slate-400">Descanso</span>
          <span
            role="timer"
            className={`text-[min(3.75rem,9dvh)] leading-none font-black tabular-nums ${ending ? 'text-amber-300' : ''}`}
          >
            {clock(seconds)}
          </span>
        </div>
      </div>
      <div className="grid w-full grid-cols-2 gap-3">
        <button type="button" className="btn-secondary min-h-16 text-xl" onClick={() => extendRest(-15)}>
          −15 s
        </button>
        <button type="button" className="btn-secondary min-h-16 text-xl" onClick={() => extendRest(15)}>
          +15 s
        </button>
        <button type="button" className="btn-primary col-span-2 min-h-18 text-xl" onClick={endRest}>
          <SkipForward /> Saltar descanso
        </button>
      </div>
    </div>
  );
}
