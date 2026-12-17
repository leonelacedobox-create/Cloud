/**
 * Movimientos sin equipo para rutinas guiadas. MET del Compendium of Physical Activities
 * (calistenia vigorosa ~8, burpees ~10, estiramiento ~2.3). El descanso activo entre bloques es MET 2.
 */
export type MoveId =
  | 'jacks'
  | 'squats'
  | 'pushups'
  | 'climbers'
  | 'burpees'
  | 'lunges'
  | 'plank'
  | 'knees'
  | 'situps'
  | 'skaters'
  | 'jog'
  | 'arms'
  | 'legSwings'
  | 'hips'
  | 'buttKicks'
  | 'quad'
  | 'hamstring'
  | 'calf'
  | 'hipFlexor'
  | 'glute'
  | 'child'
  | 'work';

export interface MoveDef {
  label: string;
  met: number;
  /** consigna corta que se lee en pantalla y se dice en voz alta */
  cue: string;
}

export const MOVES: Record<MoveId, MoveDef> = {
  jacks: { label: 'Saltos de tijera', met: 8, cue: 'Brazos arriba, ritmo constante.' },
  squats: { label: 'Sentadillas', met: 5.5, cue: 'Cadera atrás, talones apoyados.' },
  pushups: { label: 'Flexiones', met: 8, cue: 'Cuerpo recto. Rodillas al piso si hace falta, pero no pares.' },
  climbers: { label: 'Escaladores', met: 8, cue: 'Rodillas al pecho, cadera baja.' },
  burpees: { label: 'Burpees', met: 10, cue: 'Abajo, plancha, arriba, salto.' },
  lunges: { label: 'Estocadas', met: 5, cue: 'Alternando piernas, rodilla atrás casi al piso.' },
  plank: { label: 'Plancha', met: 4, cue: 'Abdomen duro, no bajes la cadera.' },
  knees: { label: 'Rodillas arriba', met: 8, cue: 'Trote en el lugar, rodillas a la cintura.' },
  situps: { label: 'Abdominales', met: 5, cue: 'Subí con el abdomen, no con el cuello.' },
  skaters: { label: 'Saltos laterales', met: 7, cue: 'De un pie al otro, aterrizá suave.' },
  jog: { label: 'Trote en el lugar', met: 6, cue: 'Suave, soltá los hombros.' },
  arms: { label: 'Círculos de brazos', met: 2.5, cue: 'Diez adelante, diez atrás.' },
  legSwings: { label: 'Balanceo de piernas', met: 3, cue: 'Adelante y atrás, cambiá a la mitad.' },
  hips: { label: 'Círculos de cadera', met: 2.5, cue: 'Amplios, en los dos sentidos.' },
  buttKicks: { label: 'Talones a glúteos', met: 5, cue: 'Trote corto, talones arriba.' },
  quad: { label: 'Cuádriceps', met: 2.3, cue: 'Talón al glúteo, rodillas juntas. Cambiá a la mitad.' },
  hamstring: { label: 'Isquiotibiales', met: 2.3, cue: 'Pierna estirada, inclinate desde la cadera.' },
  calf: { label: 'Gemelos', met: 2.3, cue: 'Contra una pared, talón al piso. Cambiá a la mitad.' },
  hipFlexor: { label: 'Flexor de cadera', met: 2.3, cue: 'Estocada baja, empujá la cadera adelante.' },
  glute: { label: 'Glúteos', met: 2.3, cue: 'Figura cuatro, tobillo sobre la rodilla.' },
  child: { label: 'Postura del niño', met: 2, cue: 'Respirá lento. Ya terminaste.' },
  work: { label: 'Trabajo', met: 8, cue: 'A fondo.' },
};

export const REST_MET = 2;
