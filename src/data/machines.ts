import type { Machine } from '../types/gym';

type MachineSeed = Omit<Machine, 'imageUrl' | 'isCustomImage'>;

// Los `id` son estables: enlazan con la ilustración SVG, las rutinas y el
// historial guardados. No renombrar.
const SEEDS: MachineSeed[] = [
  // Pecho
  {
    id: 'press-pecho',
    name: 'Press de Pecho en Máquina',
    muscleGroup: 'Pecho',
    description: 'Espalda apoyada y agarres a la altura del pecho. Empuja sin bloquear los codos.',
    defaultWeight: 40, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 90,
  },
  {
    id: 'peck-deck',
    name: 'Aperturas en Peck Deck',
    muscleGroup: 'Pecho',
    description: 'Junta los brazos frente al pecho y vuelve despacio, sin perder la tensión.',
    defaultWeight: 30, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  {
    id: 'cruce-poleas',
    name: 'Cruce de Poleas',
    muscleGroup: 'Pecho',
    description: 'Con un paso al frente, lleva las manos hacia abajo y al centro. Peso por lado.',
    defaultWeight: 10, defaultReps: 15, defaultSets: 3, defaultRestSeconds: 60,
  },
  // Espalda
  {
    id: 'jalon-pecho',
    name: 'Jalón al Pecho',
    muscleGroup: 'Espalda',
    description: 'Muslos bajo los rodillos. Lleva la barra a la parte alta del pecho, codos hacia abajo.',
    defaultWeight: 40, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 90,
  },
  {
    id: 'remo-maquina',
    name: 'Remo en Máquina',
    muscleGroup: 'Espalda',
    description: 'Pecho contra la almohadilla. Tira de los agarres juntando los omóplatos.',
    defaultWeight: 40, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 90,
  },
  {
    id: 'remo-polea-baja',
    name: 'Remo en Polea Baja',
    muscleGroup: 'Espalda',
    description: 'Rodillas semiflexionadas y espalda recta. Lleva el agarre hacia el abdomen.',
    defaultWeight: 40, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 90,
  },
  // Piernas
  {
    id: 'prensa-piernas',
    name: 'Prensa de Piernas',
    muscleGroup: 'Piernas',
    description: 'Pies al ancho de los hombros. Baja controlando y empuja sin bloquear las rodillas.',
    defaultWeight: 80, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 120,
  },
  {
    id: 'extension-cuadriceps',
    name: 'Extensión de Cuádriceps',
    muscleGroup: 'Piernas',
    description: 'Rodillas alineadas con el eje de la máquina. Extiende y baja lentamente.',
    defaultWeight: 35, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  {
    id: 'curl-femoral',
    name: 'Curl Femoral Tumbado',
    muscleGroup: 'Piernas',
    description: 'Boca abajo, lleva los talones hacia los glúteos sin despegar la cadera.',
    defaultWeight: 30, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  {
    id: 'sentadilla-hack',
    name: 'Sentadilla Hack',
    muscleGroup: 'Piernas',
    description: 'Espalda pegada al respaldo. Baja hasta unos 90 grados y empuja con los talones.',
    defaultWeight: 40, defaultReps: 10, defaultSets: 4, defaultRestSeconds: 120,
  },
  {
    id: 'elevacion-gemelos',
    name: 'Elevación de Gemelos de Pie',
    muscleGroup: 'Piernas',
    description: 'Puntas en el escalón. Sube al máximo, pausa un segundo y baja estirando.',
    defaultWeight: 40, defaultReps: 15, defaultSets: 4, defaultRestSeconds: 45,
  },
  // Hombros
  {
    id: 'press-hombros',
    name: 'Press de Hombros en Máquina',
    muscleGroup: 'Hombros',
    description: 'Espalda apoyada. Empuja los agarres hacia arriba sin arquear la zona lumbar.',
    defaultWeight: 25, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 90,
  },
  {
    id: 'elevaciones-laterales',
    name: 'Elevaciones Laterales en Máquina',
    muscleGroup: 'Hombros',
    description: 'Sube los codos hasta la altura de los hombros, sin encoger el cuello.',
    defaultWeight: 15, defaultReps: 15, defaultSets: 3, defaultRestSeconds: 60,
  },
  // Bíceps
  {
    id: 'banco-biceps',
    name: 'Banco de Bíceps Scott',
    muscleGroup: 'Bíceps',
    description: 'Brazos apoyados en el banco inclinado. Sube la barra sin despegar los codos.',
    defaultWeight: 20, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  {
    id: 'curl-polea',
    name: 'Curl de Bíceps en Polea Baja',
    muscleGroup: 'Bíceps',
    description: 'Codos pegados al cuerpo. Flexiona sin balancear la espalda.',
    defaultWeight: 20, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  // Tríceps
  {
    id: 'polea-triceps',
    name: 'Extensión de Tríceps en Polea',
    muscleGroup: 'Tríceps',
    description: 'Codos fijos a los costados. Empuja la barra hacia abajo hasta extender los brazos.',
    defaultWeight: 20, defaultReps: 12, defaultSets: 4, defaultRestSeconds: 60,
  },
  {
    id: 'fondos-asistidos',
    name: 'Fondos Asistidos en Máquina',
    muscleGroup: 'Tríceps',
    description: 'Rodillas en la plataforma. El peso indicado es de ayuda: cuanto más, más fácil.',
    defaultWeight: 30, defaultReps: 10, defaultSets: 3, defaultRestSeconds: 90,
  },
  // Abdomen
  {
    id: 'crunch-maquina',
    name: 'Crunch Abdominal en Máquina',
    muscleGroup: 'Abdomen',
    description: 'Flexiona el tronco llevando las costillas a la cadera. No tires con los brazos.',
    defaultWeight: 25, defaultReps: 15, defaultSets: 3, defaultRestSeconds: 45,
  },
  {
    id: 'elevacion-piernas',
    name: 'Elevación de Piernas en Silla Romana',
    muscleGroup: 'Abdomen',
    description: 'Antebrazos apoyados. Sube las piernas sin balanceo y baja con control.',
    defaultWeight: 0, defaultReps: 12, defaultSets: 3, defaultRestSeconds: 60,
  },
  // Cardio (repeticiones = minutos)
  {
    id: 'cinta-correr',
    name: 'Cinta de Correr',
    muscleGroup: 'Cardio',
    description: 'Camina o corre a ritmo constante. Usa el clip de seguridad.',
    defaultWeight: 0, defaultReps: 20, defaultSets: 1, defaultRestSeconds: 60,
  },
  {
    id: 'eliptica',
    name: 'Elíptica',
    muscleGroup: 'Cardio',
    description: 'Movimiento continuo y sin impacto. Empuja y tira también con los brazos.',
    defaultWeight: 0, defaultReps: 15, defaultSets: 1, defaultRestSeconds: 60,
  },
  {
    id: 'bicicleta-estatica',
    name: 'Bicicleta Estática',
    muscleGroup: 'Cardio',
    description: 'Ajusta el sillín para que la rodilla quede casi extendida al bajar el pedal.',
    defaultWeight: 0, defaultReps: 20, defaultSets: 1, defaultRestSeconds: 60,
  },
  {
    id: 'remo-ergometro',
    name: 'Remo Ergómetro',
    muscleGroup: 'Cardio',
    description: 'Empuja con las piernas, inclina el tronco y termina tirando con los brazos.',
    defaultWeight: 0, defaultReps: 5, defaultSets: 3, defaultRestSeconds: 90,
  },
];

export const INITIAL_MACHINES: Machine[] = SEEDS.map((seed) => ({
  ...seed,
  imageUrl: '',
  isCustomImage: false,
}));
