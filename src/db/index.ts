import { openDB } from 'idb';
import type { DBSchema, IDBPDatabase } from 'idb';
import type { ActiveWorkout, Machine, Routine, WorkoutSession } from '../types/gym';
import type { Settings } from '../types/settings';
import type { GymData } from '../utils/backup';

interface GymSchema extends DBSchema {
  /** Solo máquinas creadas o modificadas; las originales están en data/machines.ts. */
  machines: { key: string; value: Machine };
  routines: { key: string; value: Routine };
  sessions: { key: string; value: WorkoutSession };
  settings: { key: 'main'; value: Settings };
  active: { key: 'main'; value: ActiveWorkout };
}

let connection: Promise<IDBPDatabase<GymSchema>> | undefined;

const open = () =>
  (connection ??= openDB<GymSchema>('gymvoz', 1, {
    upgrade(db) {
      db.createObjectStore('machines', { keyPath: 'id' });
      db.createObjectStore('routines', { keyPath: 'id' });
      db.createObjectStore('sessions', { keyPath: 'id' });
      db.createObjectStore('settings');
      db.createObjectStore('active');
    },
    // El navegador puede cerrar la conexión: la próxima operación la reabre.
    terminated() {
      connection = undefined;
    },
  }));

export async function loadAll() {
  const db = await open();
  const [machines, routines, sessions, settings, active] = await Promise.all([
    db.getAll('machines'),
    db.getAll('routines'),
    db.getAll('sessions'),
    db.get('settings', 'main'),
    db.get('active', 'main'),
  ]);
  return { machines, routines, sessions, settings, active };
}

export const saveMachine = async (machine: Machine) => (await open()).put('machines', machine);
export const saveRoutine = async (routine: Routine) => (await open()).put('routines', routine);
export const deleteRoutine = async (id: string) => (await open()).delete('routines', id);
export const deleteSession = async (id: string) => (await open()).delete('sessions', id);
export const saveSettings = async (settings: Settings) =>
  (await open()).put('settings', settings, 'main');

export async function deleteMachine(id: string, updatedRoutines: Routine[]) {
  const tx = (await open()).transaction(['machines', 'routines'], 'readwrite');
  await Promise.all([
    tx.objectStore('machines').delete(id),
    ...updatedRoutines.map((routine) => tx.objectStore('routines').put(routine)),
    tx.done,
  ]);
}

export async function saveActive(active: ActiveWorkout | null) {
  const db = await open();
  await (active ? db.put('active', active, 'main') : db.delete('active', 'main'));
}

/** Pasa el entrenamiento terminado al historial en una sola transacción. */
export async function finishActive(session: WorkoutSession) {
  const tx = (await open()).transaction(['sessions', 'active'], 'readwrite');
  await Promise.all([
    tx.objectStore('sessions').put(session),
    tx.objectStore('active').delete('main'),
    tx.done,
  ]);
}

/** Sustituye todos los datos. Si algo falla, la transacción deja los anteriores intactos. */
export async function replaceAll(data: GymData) {
  const tx = (await open()).transaction(
    ['machines', 'routines', 'sessions', 'settings', 'active'],
    'readwrite',
  );
  const machines = tx.objectStore('machines');
  const routines = tx.objectStore('routines');
  const sessions = tx.objectStore('sessions');
  await Promise.all([
    machines.clear(),
    routines.clear(),
    sessions.clear(),
    tx.objectStore('active').clear(),
    ...data.machines.map((machine) => machines.put(machine)),
    ...data.routines.map((routine) => routines.put(routine)),
    ...data.sessions.map((session) => sessions.put(session)),
    tx.objectStore('settings').put(data.settings, 'main'),
    tx.done,
  ]);
}
