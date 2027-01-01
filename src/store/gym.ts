import { create } from 'zustand';
import { INITIAL_MACHINES } from '../data/machines';
import * as db from '../db';
import type { ActiveWorkout, Machine, Routine, RoutineItem, WorkoutSession } from '../types/gym';
import type { Settings } from '../types/settings';
import { DEFAULT_SETTINGS } from '../utils/backup';
import type { GymData } from '../utils/backup';
import { createId } from '../utils/id';
import { findRecords } from '../utils/progress';
import { fromKg } from '../utils/units';
import { configureVoice, phrases, speak, stopSpeaking } from '../utils/voice';
import type { SetAnnouncement } from '../utils/voice';
import * as workout from '../utils/workout';

const INITIAL_IDS = new Set(INITIAL_MACHINES.map((machine) => machine.id));

export const isBuiltIn = (machineId: string): boolean => INITIAL_IDS.has(machineId);

/** Catálogo original con los cambios del usuario encima, más sus máquinas propias. */
function mergeMachines(saved: Machine[]): Machine[] {
  const byId = new Map(saved.map((machine) => [machine.id, machine]));
  return [
    ...INITIAL_MACHINES.map((machine) => byId.get(machine.id) ?? machine),
    ...saved.filter((machine) => !isBuiltIn(machine.id)),
  ];
}

const newestFirst = (sessions: WorkoutSession[]) =>
  [...sessions].sort((a, b) => b.date.localeCompare(a.date));

interface GymState {
  ready: boolean;
  storageError: string | null;
  machines: Machine[];
  routines: Routine[];
  sessions: WorkoutSession[];
  settings: Settings;
  active: ActiveWorkout | null;
  /** Entrenamiento recién terminado, para mostrar el resumen. */
  finished: WorkoutSession | null;

  load: () => Promise<void>;
  dismissStorageError: () => void;
  saveMachine: (machine: Machine) => void;
  deleteMachine: (id: string) => void;
  /** Crea una rutina y devuelve su id. Si el nombre ya existe, le añade un número. */
  createRoutine: (name: string, items?: RoutineItem[]) => string;
  saveRoutine: (routine: Routine) => void;
  deleteRoutine: (id: string) => void;
  deleteSession: (id: string) => void;
  updateSettings: (change: Partial<Settings>) => void;
  exportData: () => GymData;
  importData: (data: GymData) => Promise<void>;

  startWorkout: (routine: Routine) => void;
  completeSet: () => void;
  startCardio: () => void;
  undoSet: () => void;
  adjustSet: (change: { weight?: number; reps?: number }) => void;
  /** Descanso del ejercicio actual, solo para este entrenamiento. */
  adjustRest: (seconds: number) => void;
  extendRest: (seconds: number) => void;
  endRest: () => void;
  postponeMachine: () => void;
  /** Termina y guarda en el historial, salvo que no se completara ninguna serie. */
  finishWorkout: () => void;
  dismissFinished: () => void;
}

export const useGymStore = create<GymState>()((set, get) => {
  /** La interfaz se actualiza al momento; si el guardado falla, se avisa. */
  const persist = (operation: Promise<unknown>) => {
    operation.catch((error: unknown) => {
      console.error(error);
      set({
        storageError:
          error instanceof DOMException && error.name === 'QuotaExceededError'
            ? 'No queda espacio en el teléfono. El último cambio no se guardó.'
            : 'No se pudo guardar el último cambio. Exporta tus datos desde Ajustes.',
      });
    });
  };

  const setActive = (active: ActiveWorkout | null) => {
    set({ active });
    persist(db.saveActive(active));
  };

  const announcement = (active: ActiveWorkout): SetAnnouncement | null => {
    const step = workout.currentStep(active);
    if (!step) return null;
    const { machines, settings } = get();
    const machine = machines.find(({ id }) => id === step.item.machineId);
    return {
      setNumber: step.log.setNumber,
      machineName: machine?.name ?? 'Ejercicio',
      muscleGroup: machine?.muscleGroup ?? 'Pecho',
      weight: fromKg(step.log.weight, settings.unit),
      unit: settings.unit,
      reps: step.log.reps,
    };
  };

  const announceSet = (active: ActiveWorkout, queue = false) => {
    const next = announcement(active);
    if (next) speak(phrases.setStart(next), { queue });
  };

  return {
    ready: false,
    storageError: null,
    machines: INITIAL_MACHINES,
    routines: [],
    sessions: [],
    settings: DEFAULT_SETTINGS,
    active: null,
    finished: null,

    async load() {
      try {
        const saved = await db.loadAll();
        // Los ajustes guardados por una versión anterior pueden no tener todos los campos.
        const settings = { ...DEFAULT_SETTINGS, ...saved.settings };
        configureVoice(settings.voice);
        set({
          ready: true,
          machines: mergeMachines(saved.machines),
          routines: saved.routines,
          sessions: newestFirst(saved.sessions),
          settings,
          active: saved.active ?? null,
        });
      } catch (error) {
        console.error(error);
        set({
          ready: true,
          storageError: 'Este navegador no permite guardar datos. Los cambios se perderán al cerrar.',
        });
      }
    },

    dismissStorageError: () => set({ storageError: null }),

    saveMachine(machine) {
      const { machines } = get();
      const exists = machines.some(({ id }) => id === machine.id);
      set({
        machines: exists
          ? machines.map((current) => (current.id === machine.id ? machine : current))
          : [...machines, machine],
      });
      persist(db.saveMachine(machine));
    },

    deleteMachine(id) {
      if (isBuiltIn(id)) return;
      const affected = get()
        .routines.filter((routine) => routine.items.some((item) => item.machineId === id))
        .map((routine) => ({
          ...routine,
          items: routine.items.filter((item) => item.machineId !== id),
        }));
      set(({ machines, routines }) => ({
        machines: machines.filter((machine) => machine.id !== id),
        routines: routines.map((routine) => affected.find((r) => r.id === routine.id) ?? routine),
      }));
      persist(db.deleteMachine(id, affected));
    },

    createRoutine(baseName, items = []) {
      const names = new Set(get().routines.map(({ name }) => name));
      let name = baseName;
      for (let number = 2; names.has(name); number++) name = `${baseName} ${number}`;
      const routine: Routine = {
        id: createId(),
        name,
        items: items.map((item) => ({ ...item, id: createId() })),
      };
      get().saveRoutine(routine);
      return routine.id;
    },

    saveRoutine(routine) {
      const { routines } = get();
      const exists = routines.some(({ id }) => id === routine.id);
      set({
        routines: exists
          ? routines.map((current) => (current.id === routine.id ? routine : current))
          : [...routines, routine],
      });
      persist(db.saveRoutine(routine));
    },

    deleteRoutine(id) {
      set(({ routines }) => ({ routines: routines.filter((routine) => routine.id !== id) }));
      persist(db.deleteRoutine(id));
    },

    deleteSession(id) {
      set(({ sessions }) => ({ sessions: sessions.filter((session) => session.id !== id) }));
      persist(db.deleteSession(id));
    },

    updateSettings(change) {
      const settings = { ...get().settings, ...change };
      configureVoice(settings.voice);
      set({ settings });
      persist(db.saveSettings(settings));
    },

    exportData() {
      const { machines, routines, sessions, settings } = get();
      return {
        machines: machines.filter((machine) => !INITIAL_MACHINES.includes(machine)),
        routines,
        sessions,
        settings,
      };
    },

    async importData(data) {
      await db.replaceAll(data);
      stopSpeaking();
      configureVoice(data.settings.voice);
      set({
        machines: mergeMachines(data.machines),
        routines: data.routines,
        sessions: newestFirst(data.sessions),
        settings: data.settings,
        active: null,
      });
    },

    startWorkout(routine) {
      if (routine.items.length === 0) return;
      const active = workout.startWorkout(routine, Date.now());
      set({ finished: null });
      setActive(active);
      announceSet(active);
    },

    completeSet() {
      const { active } = get();
      if (!active || active.rest) return;
      const { active: next, outcome } = workout.completeSet(active, Date.now());
      if (outcome === 'finished') {
        set({ active: next });
        get().finishWorkout();
        return;
      }
      setActive(next);
      const upcoming = announcement(next);
      if (!upcoming) return;
      speak(
        outcome === 'next-machine'
          ? phrases.machineChange(upcoming.machineName)
          : phrases.setComplete(next.rest?.totalSeconds ?? 0),
      );
      if (!next.rest) announceSet(next, true);
    },

    startCardio() {
      const { active } = get();
      const step = active && workout.currentStep(active);
      if (!active || !step) return;
      setActive(workout.startCardio(active, Date.now()));
      speak(phrases.cardioStart(step.log.reps));
    },

    undoSet() {
      const { active } = get();
      if (!active?.lastCompleted) return;
      const previous = workout.undoSet(active);
      setActive(previous);
      announceSet(previous);
    },

    adjustSet(change) {
      const { active } = get();
      if (active) setActive(workout.adjustSet(active, change));
    },

    adjustRest(seconds) {
      const { active } = get();
      if (active) setActive(workout.adjustRest(active, seconds));
    },

    extendRest(seconds) {
      const { active } = get();
      if (active) setActive(workout.extendRest(active, seconds, Date.now()));
    },

    endRest() {
      const { active } = get();
      if (!active?.rest) return;
      const next = { ...active, rest: null };
      setActive(next);
      const upcoming = announcement(next);
      if (!upcoming) return;
      speak(
        active.rest.changesMachine
          ? phrases.restOverNewMachine(upcoming)
          : phrases.restOver(upcoming.setNumber),
      );
    },

    postponeMachine() {
      const { active } = get();
      const itemIndex = active && workout.nextPendingIndex(active);
      if (!active || itemIndex === null) return;
      const next = { ...active, itemIndex, rest: null, cardio: null };
      setActive(next);
      announceSet(next);
    },

    finishWorkout() {
      const { active } = get();
      if (!active) return;
      const { session } = active;
      const { machines, sessions: previous } = get();
      if (workout.sessionStats(session).completed === 0) {
        stopSpeaking();
        setActive(null);
        return;
      }
      set(({ sessions }) => ({
        active: null,
        finished: session,
        sessions: newestFirst([session, ...sessions]),
      }));
      persist(db.finishActive(session));
      speak(phrases.workoutComplete());
      const records = findRecords(session, previous).flatMap(
        (id) => machines.find((machine) => machine.id === id)?.name ?? [],
      );
      if (records.length > 0) speak(phrases.newRecord(records), { queue: true });
    },

    dismissFinished: () => set({ finished: null }),
  };
});

export const newRoutineItem = (machine: Machine): RoutineItem => ({
  id: createId(),
  machineId: machine.id,
  targetSets: machine.defaultSets,
  targetReps: machine.defaultReps,
  targetWeight: machine.defaultWeight,
  restSeconds: machine.defaultRestSeconds,
});
