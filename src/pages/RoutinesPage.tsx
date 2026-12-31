import { ChevronRight, Play, Plus } from 'lucide-react';
import { Link, useNavigate } from 'react-router-dom';
import { Page } from '../components/Page';
import { useStartWorkout } from '../hooks/useStartWorkout';
import { useGymStore } from '../store/gym';

export function RoutinesPage() {
  const routines = useGymStore((state) => state.routines);
  const createRoutine = useGymStore((state) => state.createRoutine);
  const navigate = useNavigate();
  const start = useStartWorkout();
  const create = () => void navigate(`/routines/${createRoutine()}`);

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
    </Page>
  );
}
