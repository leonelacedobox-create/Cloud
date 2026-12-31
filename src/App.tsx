import { MachineImage } from './components/MachineImage';
import { INITIAL_MACHINES } from './data/machines';
import { phrases, speak } from './utils/voice';

/** Vista provisional de la fase 1 para revisar ilustraciones y voz. Se sustituye en la fase 2. */
export default function App() {
  return (
    <main className="mx-auto max-w-5xl p-4">
      <h1 className="text-2xl font-bold">GymVoz: revisión de la fase 1</h1>
      <p className="mt-1 text-slate-400">Toca una máquina para escuchar su aviso de inicio.</p>
      <ul className="mt-4 grid grid-cols-2 gap-3 md:grid-cols-4">
        {INITIAL_MACHINES.map((machine) => (
          <li key={machine.id}>
            <button
              type="button"
              className="flex h-full w-full flex-col overflow-hidden rounded-xl bg-slate-800 text-left"
              onClick={() =>
                speak(
                  phrases.setStart({
                    setNumber: 1,
                    machineName: machine.name,
                    muscleGroup: machine.muscleGroup,
                    weight: machine.defaultWeight,
                    unit: 'kg',
                    reps: machine.defaultReps,
                  }),
                )
              }
            >
              <MachineImage machine={machine} className="aspect-4/3 w-full" />
              <span className="block p-3 text-sm font-semibold">{machine.name}</span>
            </button>
          </li>
        ))}
      </ul>
    </main>
  );
}
