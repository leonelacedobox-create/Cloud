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
  /** Entrada de la rutina de la que procede, para poder actualizarla al terminar. */
  routineItemId?: string;
}

export interface WorkoutSession {
  id: string;
  /** Fecha en formato ISO 8601. */
  date: string;
  name: string;
  items: WorkoutItem[];
  routineId?: string;
}

/** Ejercicio planificado en una rutina: un WorkoutItem que aún no tiene registros. */
export interface RoutineItem extends Omit<WorkoutItem, 'logs' | 'routineItemId'> {
  /** Propio de la entrada: la misma máquina puede aparecer dos veces. */
  id: string;
}

export interface Routine {
  id: string;
  name: string;
  items: RoutineItem[];
}

/** Se guarda la hora de fin, no los segundos, para que la cuenta siga siendo exacta
 *  aunque el navegador congele la app. */
export interface Countdown {
  endsAt: number;
  totalSeconds: number;
}

/** Entrenamiento en curso. Se guarda en cada cambio para sobrevivir a un cierre de la app. */
export interface ActiveWorkout {
  session: WorkoutSession;
  itemIndex: number;
  /** null: toca hacer la serie. */
  rest: (Countdown & { changesMachine: boolean }) | null;
  /** Cronómetro de la serie de cardio en marcha. */
  cardio?: Countdown | null;
  /** Última serie completada, para poder deshacerla. */
  lastCompleted?: { itemIndex: number; setNumber: number; reps: number } | null;
}
