import { useState } from 'react';
import { useGymStore } from '../store/gym';
import { machineProgress } from '../utils/progress';
import { fromKg } from '../utils/units';
import { ProgressChart } from './ProgressChart';

/** Evolución de una máquina: mejor serie de cada entrenamiento. */
export function ProgressSection() {
  const machines = useGymStore((state) => state.machines);
  const sessions = useGymStore((state) => state.sessions);
  const unit = useGymStore((state) => state.settings.unit);
  const [selected, setSelected] = useState<string | null>(null);

  const used = machines.filter(({ id }) => machineProgress(sessions, id).length > 0);
  const machine = used.find(({ id }) => id === selected) ?? used[0];
  if (!machine) return null;

  const progress = machineProgress(sessions, machine.id);
  const isCardio = machine.muscleGroup === 'Cardio';
  // Sin carga (peso corporal o cardio) lo que progresa son las repeticiones o los minutos.
  const byWeight = progress.some(({ weight }) => weight > 0);
  const measure = byWeight ? unit : isCardio ? 'min' : 'reps';
  const points = progress.map(({ sessionId, date, weight, reps }) => ({
    id: sessionId,
    date: new Date(date),
    value: byWeight ? fromKg(weight, unit) : reps,
    detail: byWeight ? `${reps} reps` : '',
  }));

  return (
    <section className="rounded-2xl bg-slate-900 p-4">
      <h2 className="mb-3 text-lg font-bold">Progreso</h2>
      <label>
        <span className="sr-only">Máquina</span>
        <select
          className="field"
          value={machine.id}
          onChange={(event) => setSelected(event.target.value)}
        >
          {used.map(({ id, name }) => (
            <option key={id} value={id}>
              {name}
            </option>
          ))}
        </select>
      </label>
      <p className="mt-3 text-sm text-slate-300">
        {byWeight
          ? `Peso máximo por entrenamiento (${unit})`
          : isCardio
            ? 'Serie más larga por entrenamiento (min)'
            : 'Más repeticiones por entrenamiento'}
      </p>
      {points.length === 1 ? (
        <p className="py-6 text-center text-slate-400">
          Vuelve a usar esta máquina para ver tu evolución.
        </p>
      ) : (
        <ProgressChart key={machine.id} points={points} measure={measure} />
      )}
    </section>
  );
}
