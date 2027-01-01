export interface RoutineTemplate {
  name: string;
  description: string;
  machineIds: string[];
}

/** Rutinas de partida. Usan los valores iniciales de cada máquina y luego se editan. */
export const ROUTINE_TEMPLATES: RoutineTemplate[] = [
  {
    name: 'Cuerpo completo',
    description: 'Un ejercicio por grupo muscular. Ideal para empezar.',
    machineIds: ['prensa-piernas', 'press-pecho', 'jalon-pecho', 'press-hombros', 'crunch-maquina'],
  },
  {
    name: 'Pecho y tríceps',
    description: 'Día de empuje.',
    machineIds: ['press-pecho', 'peck-deck', 'cruce-poleas', 'polea-triceps', 'fondos-asistidos'],
  },
  {
    name: 'Espalda y bíceps',
    description: 'Día de tirón.',
    machineIds: ['jalon-pecho', 'remo-maquina', 'remo-polea-baja', 'banco-biceps', 'curl-polea'],
  },
  {
    name: 'Pierna y hombro',
    description: 'Tren inferior y deltoides.',
    machineIds: [
      'prensa-piernas',
      'extension-cuadriceps',
      'curl-femoral',
      'elevacion-gemelos',
      'press-hombros',
      'elevaciones-laterales',
    ],
  },
];
