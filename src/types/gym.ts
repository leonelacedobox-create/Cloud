export const MUSCLE_GROUPS = [
  'Pecho',
  'Espalda',
  'Piernas',
  'Hombros',
  'Bíceps',
  'Tríceps',
  'Abdomen',
  'Cardio',
] as const;

export type MuscleGroup = (typeof MUSCLE_GROUPS)[number];

export type WeightUnit = 'kg' | 'lb';

/**
 * Convenciones comunes a máquinas y sesiones:
 * - Los pesos se guardan siempre en kg; `lb` es solo una unidad de presentación.
 * - Peso 0 significa "sin carga" (peso corporal o cardio).
 * - En el grupo 'Cardio', las repeticiones representan minutos.
 */
export interface Machine {
  id: string;
  name: string;
  muscleGroup: MuscleGroup;
  description: string;
  /** Imagen del usuario (foto o URL). Vacío: se dibuja <MachineIllustration />. */
  imageUrl: string;
  isCustomImage: boolean;
  defaultWeight: number;
  defaultReps: number;
  defaultSets: number;
  defaultRestSeconds: number;
}

export interface WorkoutSetLog {
  setNumber: number;
  weight: number;
  reps: number;
  completed: boolean;
}

export interface WorkoutItem {
  machineId: string;
  targetSets: number;
  targetReps: number;
  targetWeight: number;
  restSeconds: number;
  logs: WorkoutSetLog[];
}

export interface WorkoutSession {
  id: string;
  /** Fecha en formato ISO 8601. */
  date: string;
  name: string;
  items: WorkoutItem[];
}
