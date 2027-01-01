import { MUSCLE_GROUPS } from '../types/gym';
import type {
  Machine,
  MuscleGroup,
  Routine,
  RoutineItem,
  WorkoutItem,
  WorkoutSession,
  WorkoutSetLog,
} from '../types/gym';
import type { Settings } from '../types/settings';
import { createId } from './id';
import { DEFAULT_VOICE_SETTINGS, MAX_RATE, MIN_RATE } from './voice';

export interface GymData {
  /** Solo las máquinas creadas o modificadas por el usuario; el resto viene con la app. */
  machines: Machine[];
  routines: Routine[];
  sessions: WorkoutSession[];
  settings: Settings;
}

const APP = 'gymvoz';
const VERSION = 1;

export const DEFAULT_SETTINGS: Settings = {
  unit: 'kg',
  voice: DEFAULT_VOICE_SETTINGS,
  vibration: true,
};

export const serializeBackup = (data: GymData, now = new Date()): string =>
  JSON.stringify({ app: APP, version: VERSION, exportedAt: now.toISOString(), ...data });

/* El archivo puede venir editado o dañado: se comprueba campo a campo y se
   rechaza entero ante cualquier error, para no mezclar datos corruptos. */

class BackupError extends Error {}

type Fields = Record<string, unknown>;

function object(value: unknown, where: string): Fields {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    throw new BackupError(`Copia dañada: ${where}.`);
  }
  return value as Fields;
}

function list<T>(value: unknown, where: string, parse: (item: Fields, where: string) => T): T[] {
  if (!Array.isArray(value)) throw new BackupError(`Copia dañada: ${where}.`);
  return value.map((item, i) => parse(object(item, `${where} ${i + 1}`), `${where} ${i + 1}`));
}

function text(fields: Fields, key: string, where: string): string {
  const value = fields[key];
  if (typeof value !== 'string') throw new BackupError(`Copia dañada: ${key} en ${where}.`);
  return value;
}

function number(fields: Fields, key: string, where: string, min: number, max: number): number {
  const value = fields[key];
  if (typeof value !== 'number' || !(value >= min && value <= max)) {
    throw new BackupError(`Copia dañada: ${key} en ${where}.`);
  }
  return value;
}

export const LIMITS = { weight: 1000, reps: 999, sets: 20, rest: 900 } as const;

function parseMachine(fields: Fields, where: string): Machine {
  const muscleGroup = text(fields, 'muscleGroup', where) as MuscleGroup;
  if (!MUSCLE_GROUPS.includes(muscleGroup)) {
    throw new BackupError(`Copia dañada: grupo muscular en ${where}.`);
  }
  const imageUrl = text(fields, 'imageUrl', where);
  if (imageUrl && !/^(https?:\/\/|data:image\/)/i.test(imageUrl)) {
    throw new BackupError(`Copia dañada: imagen en ${where}.`);
  }
  return {
    id: text(fields, 'id', where),
    name: text(fields, 'name', where),
    muscleGroup,
    description: text(fields, 'description', where),
    imageUrl,
    isCustomImage: imageUrl !== '',
    defaultWeight: number(fields, 'defaultWeight', where, 0, LIMITS.weight),
    defaultReps: number(fields, 'defaultReps', where, 1, LIMITS.reps),
    defaultSets: number(fields, 'defaultSets', where, 1, LIMITS.sets),
    defaultRestSeconds: number(fields, 'defaultRestSeconds', where, 0, LIMITS.rest),
  };
}

const parseTargets = (fields: Fields, where: string): Omit<WorkoutItem, 'logs' | 'routineItemId'> => ({
  machineId: text(fields, 'machineId', where),
  targetSets: number(fields, 'targetSets', where, 1, LIMITS.sets),
  targetReps: number(fields, 'targetReps', where, 1, LIMITS.reps),
  targetWeight: number(fields, 'targetWeight', where, 0, LIMITS.weight),
  restSeconds: number(fields, 'restSeconds', where, 0, LIMITS.rest),
});

const parseRoutine = (fields: Fields, where: string): Routine => ({
  id: text(fields, 'id', where),
  name: text(fields, 'name', where),
  items: list(fields.items, `ejercicio de ${where}`, (item, at): RoutineItem => ({
    id: typeof item.id === 'string' ? item.id : createId(),
    ...parseTargets(item, at),
  })),
});

const parseLog = (fields: Fields, where: string): WorkoutSetLog => ({
  setNumber: number(fields, 'setNumber', where, 1, LIMITS.sets),
  weight: number(fields, 'weight', where, 0, LIMITS.weight),
  reps: number(fields, 'reps', where, 0, LIMITS.reps),
  completed: fields.completed === true,
});

function parseSession(fields: Fields, where: string): WorkoutSession {
  const date = text(fields, 'date', where);
  if (Number.isNaN(Date.parse(date))) throw new BackupError(`Copia dañada: fecha en ${where}.`);
  return {
    id: text(fields, 'id', where),
    date,
    name: text(fields, 'name', where),
    ...(typeof fields.routineId === 'string' && { routineId: fields.routineId }),
    items: list(fields.items, `ejercicio de ${where}`, (item, at) => ({
      ...parseTargets(item, at),
      logs: list(item.logs, `serie de ${at}`, parseLog),
      ...(typeof item.routineItemId === 'string' && { routineItemId: item.routineItemId }),
    })),
  };
}

function parseSettings(value: unknown): Settings {
  const fields = object(value, 'ajustes');
  const voice = object(fields.voice, 'ajustes de voz');
  return {
    unit: fields.unit === 'lb' ? 'lb' : 'kg',
    vibration: fields.vibration !== false,
    voice: {
      enabled: voice.enabled !== false,
      voiceURI: typeof voice.voiceURI === 'string' ? voice.voiceURI : null,
      rate: number(voice, 'rate', 'ajustes de voz', MIN_RATE, MAX_RATE),
    },
  };
}

export function parseBackup(json: string): GymData {
  let parsed: unknown;
  try {
    parsed = JSON.parse(json);
  } catch {
    throw new BackupError('El archivo no es una copia de GymVoz.');
  }
  const root = object(parsed, 'contenido');
  if (root.app !== APP) throw new BackupError('El archivo no es una copia de GymVoz.');
  if (root.version !== VERSION) {
    throw new BackupError('La copia es de otra versión de GymVoz. Actualiza la app.');
  }
  return {
    machines: list(root.machines, 'máquina', parseMachine),
    routines: list(root.routines, 'rutina', parseRoutine),
    sessions: list(root.sessions, 'entrenamiento', parseSession),
    settings: parseSettings(root.settings),
  };
}
