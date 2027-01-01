import { SkipForward } from 'lucide-react';
import { useGymStore } from '../store/gym';
import type { ActiveWorkout } from '../types/gym';
import { CountdownRing } from './CountdownRing';

/** Descanso entre series con botones grandes. */
export function RestTimer({ rest }: { rest: NonNullable<ActiveWorkout['rest']> }) {
  const extendRest = useGymStore((state) => state.extendRest);
  const endRest = useGymStore((state) => state.endRest);

  return (
    <div className="flex flex-1 flex-col items-center justify-evenly gap-3">
      <CountdownRing label="Descanso" countdown={rest} />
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
