import { ArrowDown, ArrowUp, ChevronLeft, Copy, Play, Plus, Trash2, X } from 'lucide-react';
import { useState } from 'react';
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom';
import { MachineBrowser } from '../components/MachineBrowser';
import { MachineImage } from '../components/MachineImage';
import { Modal } from '../components/Modal';
import { TargetFields } from '../components/TargetFields';
import { useStartWorkout } from '../hooks/useStartWorkout';
import { newRoutineItem, useGymStore } from '../store/gym';
import type { RoutineItem } from '../types/gym';

const REST_PRESETS = [30, 45, 60, 90, 120, 180];

export function RoutineEditorPage() {
  const { routineId } = useParams();
  const routine = useGymStore((state) => state.routines.find(({ id }) => id === routineId));
  const machines = useGymStore((state) => state.machines);
  const saveRoutine = useGymStore((state) => state.saveRoutine);
  const createRoutine = useGymStore((state) => state.createRoutine);
  const deleteRoutine = useGymStore((state) => state.deleteRoutine);
  const [picking, setPicking] = useState(false);
  const navigate = useNavigate();
  const start = useStartWorkout();

  if (!routine) return <Navigate to="/routines" replace />;
  const { items } = routine;

  const setItems = (next: RoutineItem[]) => saveRoutine({ ...routine, items: next });
  const updateItem = (id: string, change: Partial<RoutineItem>) =>
    setItems(items.map((item) => (item.id === id ? { ...item, ...change } : item)));
  const move = (index: number, offset: -1 | 1) => {
    const next = [...items];
    const [moved] = next.splice(index, 1);
    next.splice(index + offset, 0, moved!);
    setItems(next);
  };
  const duplicate = () =>
    void navigate(`/routines/${createRoutine(`${routine.name} (copia)`, items)}`, { replace: true });
  const remove = () => {
    if (!window.confirm(`¿Eliminar la rutina "${routine.name}"? El historial se conserva.`)) return;
    void navigate('/routines', { replace: true });
    deleteRoutine(routine.id);
  };

  return (
    <main className="mx-auto max-w-2xl px-4 pt-[calc(1rem+env(safe-area-inset-top))] pb-[calc(6rem+env(safe-area-inset-bottom))]">
      <header className="mb-4 flex items-center gap-1">
        <Link to="/routines" className="btn-icon -ml-3" aria-label="Volver a rutinas">
          <ChevronLeft />
        </Link>
        <input
          className="field text-lg font-bold"
          aria-label="Nombre de la rutina"
          placeholder="Nombre de la rutina"
          maxLength={60}
          value={routine.name}
          onChange={(event) => saveRoutine({ ...routine, name: event.target.value })}
        />
        <button type="button" className="btn-icon" onClick={remove} aria-label="Eliminar rutina">
          <Trash2 size={20} />
        </button>
      </header>

      {items.length === 0 && (
        <p className="py-8 text-center text-slate-400">Esta rutina todavía no tiene máquinas.</p>
      )}
      {items.length > 1 && (
        <fieldset className="mb-3 rounded-2xl bg-slate-900 p-3">
          <legend className="float-left mb-2 w-full text-sm text-slate-300">
            Mismo descanso para todas (segundos)
          </legend>
          <div className="clear-both grid grid-cols-6 gap-2">
            {REST_PRESETS.map((seconds) => (
              <button
                key={seconds}
                type="button"
                className="btn-secondary px-0 aria-pressed:bg-cyan-400 aria-pressed:text-slate-950"
                aria-label={`${seconds} segundos de descanso para todas`}
                aria-pressed={items.every(({ restSeconds }) => restSeconds === seconds)}
                onClick={() => setItems(items.map((item) => ({ ...item, restSeconds: seconds })))}
              >
                {seconds}
              </button>
            ))}
          </div>
        </fieldset>
      )}
      <ol className="space-y-3">
        {items.map((item, index) => {
          const machine = machines.find(({ id }) => id === item.machineId);
          if (!machine) return null;
          return (
            <li key={item.id} className="rounded-2xl bg-slate-900 p-3">
              <div className="mb-3 flex items-center gap-3">
                <MachineImage machine={machine} className="h-15 w-20 shrink-0 rounded-lg" />
                <h2 className="min-w-0 flex-1 leading-tight font-semibold">{machine.name}</h2>
                <button
                  type="button"
                  className="btn-icon"
                  onClick={() => setItems(items.filter(({ id }) => id !== item.id))}
                  aria-label={`Quitar ${machine.name}`}
                >
                  <X size={20} />
                </button>
              </div>
              <TargetFields
                muscleGroup={machine.muscleGroup}
                value={{
                  weight: item.targetWeight,
                  reps: item.targetReps,
                  sets: item.targetSets,
                  rest: item.restSeconds,
                }}
                onChange={({ weight, reps, sets, rest }) =>
                  updateItem(item.id, {
                    ...(weight !== undefined && { targetWeight: weight }),
                    ...(reps !== undefined && { targetReps: reps }),
                    ...(sets !== undefined && { targetSets: sets }),
                    ...(rest !== undefined && { restSeconds: rest }),
                  })
                }
              />
              {items.length > 1 && (
                <div className="mt-3 flex items-center justify-between">
                  <span className="text-sm text-slate-400">
                    Orden: {index + 1} de {items.length}
                  </span>
                  <span className="flex gap-2">
                    <button
                      type="button"
                      className="btn-icon bg-slate-800"
                      disabled={index === 0}
                      onClick={() => move(index, -1)}
                      aria-label={`Subir ${machine.name} en el orden`}
                    >
                      <ArrowUp size={20} />
                    </button>
                    <button
                      type="button"
                      className="btn-icon bg-slate-800"
                      disabled={index === items.length - 1}
                      onClick={() => move(index, 1)}
                      aria-label={`Bajar ${machine.name} en el orden`}
                    >
                      <ArrowDown size={20} />
                    </button>
                  </span>
                </div>
              )}
            </li>
          );
        })}
      </ol>

      <div className="mt-4 space-y-3">
        <button type="button" className="btn-secondary w-full" onClick={() => setPicking(true)}>
          <Plus size={20} /> Agregar máquinas
        </button>
        {items.length > 0 && (
          <button
            type="button"
            className="btn-primary min-h-16 w-full text-lg"
            onClick={() => start(routine)}
          >
            <Play /> Empezar entrenamiento
          </button>
        )}
        {items.length > 0 && (
          <button type="button" className="btn-secondary w-full" onClick={duplicate}>
            <Copy size={18} /> Duplicar rutina
          </button>
        )}
      </div>

      {picking && (
        <Modal title="Agregar máquinas" onClose={() => setPicking(false)}>
          <MachineBrowser
            onSelect={(machine) => setItems([...items, newRoutineItem(machine)])}
            renderBadge={(machine) => {
              const count = items.filter(({ machineId }) => machineId === machine.id).length;
              return (
                count > 0 && (
                  <span className="absolute top-2 right-2 rounded-full bg-cyan-400 px-2.5 py-1 text-sm font-bold text-slate-950">
                    {count === 1 ? 'Añadida' : `Añadida ×${count}`}
                  </span>
                )
              );
            }}
          />
          <button
            type="button"
            className="btn-primary sticky bottom-3 mt-4 w-full shadow-lg"
            onClick={() => setPicking(false)}
          >
            Listo
          </button>
        </Modal>
      )}
    </main>
  );
}
