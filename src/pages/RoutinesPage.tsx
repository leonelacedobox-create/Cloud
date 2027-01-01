import { ChevronRight, Play, Plus } from 'lucide-react';
import { Link, useNavigate } from 'react-router-dom';
import { Page } from '../components/Page';
import { useStartWorkout } from '../hooks/useStartWorkout';
import { ROUTINE_TEMPLATES } from '../data/routines';
import type { RoutineTemplate } from '../data/routines';
import { newRoutineItem, useGymStore } from '../store/gym';

export function RoutinesPage() {
  const routines = useGymStore((state) => state.routines);
  const machines = useGymStore((state) => state.machines);
  const createRoutine = useGymStore((state) => state.createRoutine);
  const navigate = useNavigate();
  const start = useStartWorkout();
  const create = () => void navigate(`/routines/${createRoutine('Mi rutina')}`);
  const addTemplate = ({ name, machineIds }: RoutineTemplate) => {
    const items = machineIds.flatMap((id) => {
      const machine = machines.find((candidate) => candidate.id === id);
      return machine ? [newRoutineItem(machine)] : [];
    });
    void navigate(`/routines/${createRoutine(name, items)}`);
  };

  return (
    <Page
      title="Rutinas"
      action={
        routines.length > 0 && (
          <button type="button" className="btn-primary" onClick={create}>
            <Plus size={20} /> Nueva rutina
          </button>
        )
      }
    >
      {routines.length === 0 ? (
        <div className="rounded-2xl bg-slate-900 p-6 text-center">
          <p className="text-slate-300">
            Crea una rutina, por ejemplo "Día de pierna", y elige las máquinas en el orden en que
            vas a usarlas.
          </p>
          <button type="button" className="btn-primary mt-4 w-full" onClick={create}>
            <Plus size={20} /> Crear mi primera rutina
          </button>
        </div>
      ) : (
        <ul className="space-y-3">
          {routines.map((routine) => {
            const sets = routine.items.reduce((total, item) => total + item.targetSets, 0);
            return (
              <li key={routine.id} className="flex items-center rounded-2xl bg-slate-900 pr-3">
                <Link to={`/routines/${routine.id}`} className="flex min-w-0 flex-1 items-center gap-2 p-4">
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-lg font-semibold">
                      {routine.name || 'Sin nombre'}
                    </span>
                    <span className="text-sm text-slate-400">
                      Máquinas: {routine.items.length} · Series: {sets}
                    </span>
                  </span>
                  <ChevronRight className="shrink-0 text-slate-500" />
                </Link>
                <button
                  type="button"
                  className="btn-primary"
                  disabled={routine.items.length === 0}
                  onClick={() => start(routine)}
                  aria-label={`Empezar ${routine.name}`}
                >
                  <Play size={22} />
                </button>
              </li>
            );
          })}
        </ul>
      )}
      <section className="mt-8">
        <h2 className="text-lg font-bold">Listas para usar</h2>
        <p className="mb-3 text-sm text-slate-400">
          Agrega una y cambia lo que quieras. Ajusta los pesos a tu nivel.
        </p>
        <ul className="space-y-3">
          {ROUTINE_TEMPLATES.map((template) => (
            <li key={template.name}>
              <button
                type="button"
                className="flex w-full items-center gap-3 rounded-2xl border border-slate-800 p-4 text-left active:bg-slate-900"
                onClick={() => addTemplate(template)}
              >
                <span className="flex-1">
                  <span className="block font-semibold">{template.name}</span>
                  <span className="text-sm text-slate-400">
                    {template.description} Máquinas: {template.machineIds.length}.
                  </span>
                </span>
                <Plus className="shrink-0 text-cyan-300" />
              </button>
            </li>
          ))}
        </ul>
      </section>
    </Page>
  );
}
