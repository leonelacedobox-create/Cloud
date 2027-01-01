import {
  Check,
  ChevronLeft,
  Flag,
  Play,
  Save,
  Square,
  Timer,
  Trophy,
  Undo2,
  Volume2,
  VolumeX,
} from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { CountdownRing } from '../components/CountdownRing';
import { MachineImage } from '../components/MachineImage';
import { NumberField } from '../components/NumberField';
import { Page } from '../components/Page';
import { RestTimer } from '../components/RestTimer';
import { SessionDetail, describeLogs } from '../components/SessionDetail';
import { useStartWorkout } from '../hooks/useStartWorkout';
import { useWakeLock } from '../hooks/useWakeLock';
import { useGymStore } from '../store/gym';
import type { ActiveWorkout, Machine, WorkoutSession } from '../types/gym';
import { LIMITS } from '../utils/backup';
import { findRecords, lastLogs, routineWithResults } from '../utils/progress';
import { fromKg, toKg, weightStep } from '../utils/units';
import { phrases, speak } from '../utils/voice';
import { currentStep, nextPendingIndex, sessionStats } from '../utils/workout';

export function WorkoutPage() {
  const active = useGymStore((state) => state.active);
  const finished = useGymStore((state) => state.finished);
  if (active) return <ActiveView active={active} />;
  if (finished) return <SummaryView session={finished} />;
  return <ChooseRoutineView />;
}

function ChooseRoutineView() {
  const routines = useGymStore((state) => state.routines).filter(({ items }) => items.length > 0);
  const start = useStartWorkout();
  return (
    <Page title="Entrenar">
      {routines.length === 0 ? (
        <div className="rounded-2xl bg-slate-900 p-6 text-center">
          <p className="text-slate-300">Para entrenar necesitas una rutina con alguna máquina.</p>
          <Link to="/routines" className="btn-primary mt-4 w-full">
            Ir a rutinas
          </Link>
        </div>
      ) : (
        <>
          <p className="mb-3 text-slate-300">¿Qué toca hoy?</p>
          <ul className="space-y-3">
            {routines.map((routine) => (
              <li key={routine.id}>
                <button
                  type="button"
                  className="btn-secondary min-h-18 w-full justify-between text-lg"
                  onClick={() => start(routine)}
                >
                  <span className="truncate">{routine.name || 'Sin nombre'}</span>
                  <Play className="shrink-0 text-cyan-300" />
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
    </Page>
  );
}

function SummaryView({ session }: { session: WorkoutSession }) {
  const dismiss = useGymStore((state) => state.dismissFinished);
  const machines = useGymStore((state) => state.machines);
  const sessions = useGymStore((state) => state.sessions);
  const routine = useGymStore((state) => state.routines.find(({ id }) => id === session.routineId));
  const saveRoutine = useGymStore((state) => state.saveRoutine);
  const [routineSaved, setRoutineSaved] = useState(false);
  const { completed, total } = sessionStats(session);
  const records = findRecords(session, sessions);
  const updatedRoutine = routine && routineWithResults(routine, session);
  return (
    <Page title="¡Entrenamiento completado!">
      <p className="mb-4 text-lg text-slate-300">
        {session.name}: {completed} de {total} series. Guardado en tu historial.
      </p>
      {records.length > 0 && (
        <div className="mb-4 flex items-start gap-3 rounded-2xl bg-amber-400/15 p-4 text-amber-100">
          <Trophy className="shrink-0 text-amber-300" />
          <div>
            <p className="font-bold">¡Nuevo récord de peso!</p>
            <p>{records.map((id) => machines.find((m) => m.id === id)?.name).join(', ')}</p>
          </div>
        </div>
      )}
      <div className="rounded-2xl bg-slate-900 p-4">
        <SessionDetail session={session} />
      </div>
      {updatedRoutine && (
        <button
          type="button"
          className="btn-secondary mt-4 min-h-14 w-full"
          onClick={() => {
            saveRoutine(updatedRoutine);
            setRoutineSaved(true);
          }}
        >
          <Save size={20} /> Usar estos pesos y descansos en la rutina
        </button>
      )}
      <p role="status" className="mt-3 text-center text-green-300 empty:hidden">
        {routineSaved ? 'Rutina actualizada.' : ''}
      </p>
      <button type="button" className="btn-primary mt-4 min-h-16 w-full text-lg" onClick={dismiss}>
        Listo
      </button>
    </Page>
  );
}

const missingMachine = (id: string): Machine => ({
  id,
  name: 'Máquina eliminada',
  muscleGroup: 'Pecho',
  description: '',
  imageUrl: '',
  isCustomImage: false,
  defaultWeight: 0,
  defaultReps: 1,
  defaultSets: 1,
  defaultRestSeconds: 0,
});

function ActiveView({ active }: { active: ActiveWorkout }) {
  useWakeLock(true);
  const machines = useGymStore((state) => state.machines);
  const settings = useGymStore((state) => state.settings);
  const updateSettings = useGymStore((state) => state.updateSettings);
  const sessions = useGymStore((state) => state.sessions);
  const startCardio = useGymStore((state) => state.startCardio);
  const undoSet = useGymStore((state) => state.undoSet);
  const completeSet = useGymStore((state) => state.completeSet);
  const adjustSet = useGymStore((state) => state.adjustSet);
  const adjustRest = useGymStore((state) => state.adjustRest);
  const postponeMachine = useGymStore((state) => state.postponeMachine);
  const finishWorkout = useGymStore((state) => state.finishWorkout);

  const step = currentStep(active);
  if (!step) return null;
  const { item, log } = step;
  const { unit, voice } = settings;
  const machine =
    machines.find(({ id }) => id === item.machineId) ?? missingMachine(item.machineId);
  const isCardio = machine.muscleGroup === 'Cardio';
  const { completed, total } = sessionStats(active.session);
  const previousLogs = lastLogs(sessions, machine.id);
  const canPostpone = nextPendingIndex(active) !== null;

  const toggleVoice = () => {
    const enabled = !voice.enabled;
    updateSettings({ voice: { ...voice, enabled } });
    // Hablar dentro del toque también desbloquea la voz en iOS.
    if (enabled) speak(phrases.voiceOn());
  };
  const finish = () => {
    const question =
      completed === 0
        ? 'No has completado ninguna serie. ¿Salir sin guardar?'
        : `Llevas ${completed} de ${total} series. ¿Terminar y guardar?`;
    if (window.confirm(question)) finishWorkout();
  };

  return (
    <main className="mx-auto flex min-h-dvh max-w-lg flex-col gap-3 px-4 pt-[calc(0.5rem+env(safe-area-inset-top))] pb-[calc(1rem+env(safe-area-inset-bottom))]">
      <header>
        <div className="flex items-center">
          <Link to="/routines" className="btn-icon -ml-3" aria-label="Salir sin terminar">
            <ChevronLeft />
          </Link>
          <p className="min-w-0 flex-1 truncate font-semibold text-slate-300">
            {active.session.name}
          </p>
          <button
            type="button"
            className="btn-icon"
            onClick={undoSet}
            disabled={!active.lastCompleted}
            aria-label="Deshacer la última serie"
          >
            <Undo2 />
          </button>
          <button
            type="button"
            className="btn-icon"
            onClick={toggleVoice}
            aria-label={voice.enabled ? 'Silenciar voz' : 'Activar voz'}
          >
            {voice.enabled ? <Volume2 /> : <VolumeX className="text-red-300" />}
          </button>
          <button
            type="button"
            className="btn-icon -mr-3"
            onClick={finish}
            aria-label="Terminar entrenamiento"
          >
            <Flag />
          </button>
        </div>
        <div
          role="progressbar"
          aria-label="Series completadas"
          aria-valuenow={completed}
          aria-valuemax={total}
          className="h-1.5 overflow-hidden rounded-full bg-slate-800"
        >
          <div
            className="h-full bg-green-400 transition-[width]"
            style={{ width: `${(completed / total) * 100}%` }}
          />
        </div>
      </header>

      {active.rest ? (
        <>
          <RestTimer rest={active.rest} />
          <section className="flex items-center gap-3 rounded-2xl bg-slate-900 p-3">
            <MachineImage machine={machine} className="h-18 w-24 shrink-0 rounded-xl" />
            <div className="min-w-0">
              <p className="text-sm text-slate-400">
                {active.rest.changesMachine ? 'Cambia de máquina' : 'Después'}
              </p>
              <h1 className="leading-tight font-bold">{machine.name}</h1>
              <p className="text-sm text-cyan-300">
                Serie {log.setNumber} de {item.logs.length}
              </p>
            </div>
          </section>
        </>
      ) : active.cardio ? (
        <div className="flex flex-1 flex-col items-center justify-evenly gap-3">
          <h1 className="text-center text-2xl font-bold">{machine.name}</h1>
          <CountdownRing
            label={`Serie ${log.setNumber} de ${item.logs.length}`}
            countdown={active.cardio}
          />
          <button
            type="button"
            className="btn min-h-22 w-full bg-green-400 text-2xl font-black text-slate-950 active:bg-green-300"
            onClick={completeSet}
          >
            <Square fill="currentColor" /> Terminar ahora
          </button>
        </div>
      ) : (
        <>
          {/* La imagen ocupa el hueco que sobra: el botón principal siempre queda a la vista. */}
          <div className="relative min-h-22 flex-1">
            <MachineImage
              machine={machine}
              className="absolute inset-0 size-full rounded-2xl bg-slate-50"
            />
          </div>
          <div className="flex items-end justify-between gap-3">
            <h1 className="text-2xl leading-tight font-bold">{machine.name}</h1>
            <p className="shrink-0 text-right">
              <span className="block text-sm text-slate-400">Serie</span>
              <span className="text-4xl leading-none font-black whitespace-nowrap text-cyan-300 tabular-nums">
                {log.setNumber} / {item.logs.length}
              </span>
            </p>
          </div>
          {previousLogs.length > 0 && (
            <p className="-mt-2 truncate text-sm text-slate-300">
              Última vez: {describeLogs(previousLogs, isCardio, unit)}
            </p>
          )}
          <div className={`grid gap-3 ${isCardio ? '' : 'grid-cols-2'}`}>
            {!isCardio && (
              <NumberField
                large
                label={`Peso (${unit})`}
                value={fromKg(log.weight, unit)}
                onChange={(value) => adjustSet({ weight: toKg(value, unit) })}
                min={0}
                max={Math.floor(fromKg(LIMITS.weight, unit))}
                step={weightStep(unit)}
              />
            )}
            <NumberField
              large
              label={isCardio ? 'Minutos' : 'Repeticiones'}
              value={log.reps}
              onChange={(reps) => adjustSet({ reps })}
              min={1}
              max={LIMITS.reps}
              step={1}
              integer
            />
          </div>
          <NumberField
            inline
            label="Descanso (s)"
            value={item.restSeconds}
            onChange={adjustRest}
            min={0}
            max={LIMITS.rest}
            step={15}
            integer
          />
          {isCardio && (
            <button
              type="button"
              className="btn min-h-22 bg-green-400 text-2xl font-black text-slate-950 active:bg-green-300"
              onClick={startCardio}
            >
              <Timer size={32} strokeWidth={3} /> Iniciar {log.reps} min
            </button>
          )}
          <button
            type="button"
            className={
              isCardio
                ? 'btn-secondary min-h-14'
                : 'btn min-h-22 bg-green-400 text-2xl font-black text-slate-950 active:bg-green-300'
            }
            onClick={completeSet}
          >
            <Check size={isCardio ? 20 : 32} strokeWidth={3} /> Completar serie
          </button>
        </>
      )}
      {canPostpone && (
        <button
          type="button"
          className="btn text-slate-300 active:bg-slate-800"
          onClick={postponeMachine}
        >
          Máquina ocupada: dejar para después
        </button>
      )}
    </main>
  );
}
