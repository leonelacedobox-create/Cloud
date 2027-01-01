import { useGymStore } from '../store/gym';
import type { WeightUnit, WorkoutSession, WorkoutSetLog } from '../types/gym';
import { formatWeight } from '../utils/units';

export const describeLogs = (logs: WorkoutSetLog[], isCardio: boolean, unit: WeightUnit): string =>
  logs
    .map((log) =>
      isCardio ? `${log.reps} min` : `${formatWeight(log.weight, unit)} × ${log.reps}`,
    )
    .join(' · ');

/** Lo realizado en una sesión, ejercicio por ejercicio. */
export function SessionDetail({ session }: { session: WorkoutSession }) {
  const machines = useGymStore((state) => state.machines);
  const unit = useGymStore((state) => state.settings.unit);
  return (
    <ul className="space-y-3">
      {session.items.map((item, index) => {
        const machine = machines.find(({ id }) => id === item.machineId);
        const isCardio = machine?.muscleGroup === 'Cardio';
        const done = item.logs.filter((log) => log.completed);
        return (
          <li key={index}>
            <p className="font-semibold">{machine?.name ?? 'Máquina eliminada'}</p>
            {done.length === 0 ? (
              <p className="text-sm text-slate-500">Sin series completadas</p>
            ) : (
              <p className="text-sm text-slate-300">{describeLogs(done, isCardio, unit)}</p>
            )}
          </li>
        );
      })}
    </ul>
  );
}
