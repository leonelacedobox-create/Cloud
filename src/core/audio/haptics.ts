/**
 * Lenguaje de vibración: cada evento tiene un patrón propio, para saber qué pasó sin mirar la pantalla
 * (corriendo, con el teléfono en el brazo). Los patrones salen de una biblioteca con nombre; cada evento
 * se puede reasignar en Ajustes y la intensidad escala las duraciones.
 */
export type PatternId = 'off' | 'toque' | 'corto' | 'doble' | 'triple' | 'largo' | 'pulso' | 'escalera' | 'martillo' | 'sirena' | 'victoria' | 'llegada';

export const PATTERNS: Record<Exclude<PatternId, 'off'>, { label: string; ms: readonly number[] }> = {
  toque: { label: 'Toque', ms: [10] },
  corto: { label: 'Corto', ms: [120] },
  doble: { label: 'Doble', ms: [200, 100, 200] },
  triple: { label: 'Triple', ms: [120, 80, 120, 80, 120] },
  largo: { label: 'Largo', ms: [500] },
  pulso: { label: 'Pulso', ms: [60, 60, 60, 60, 60, 60, 60] },
  escalera: { label: 'Escalera', ms: [80, 80, 160, 80, 320] },
  martillo: { label: 'Martillo', ms: [400, 100, 400] },
  sirena: { label: 'Sirena', ms: [300, 120, 300, 120, 300, 120, 300] },
  victoria: { label: 'Victoria', ms: [300, 100, 300, 100, 600] },
  llegada: { label: 'Llegada', ms: [80, 120, 80, 120, 400] },
};
export const PATTERN_IDS = ['off', ...Object.keys(PATTERNS)] as PatternId[];
const isPatternId = (v: unknown): v is PatternId => PATTERN_IDS.includes(v as PatternId);
export const patternLabel = (id: PatternId) => (id === 'off' ? 'Apagado' : PATTERNS[id].label);

/** Grupo: carrera y entrenamiento siguen «vibración en carrera»; avisos e interfaz siguen «vibración háptica». */
export type HapticGroup = 'carrera' | 'entreno' | 'avisos' | 'interfaz';
export const GROUP_LABEL: Record<HapticGroup, string> = { carrera: 'Carrera', entreno: 'Entrenamiento', avisos: 'Avisos', interfaz: 'Interfaz' };

export const HAPTIC_EVENTS = [
  { id: 'km', label: 'Kilómetro cumplido', group: 'carrera', def: 'doble' },
  { id: 'lap', label: 'Vuelta marcada', group: 'carrera', def: 'corto' },
  { id: 'goalMark', label: 'Cuenta regresiva de la meta', group: 'carrera', def: 'corto' },
  { id: 'goalFinal', label: 'Últimos 200 m', group: 'carrera', def: 'triple' },
  { id: 'goalDone', label: 'Meta liquidada', group: 'carrera', def: 'victoria' },
  { id: 'work', label: 'Intervalo: a fondo', group: 'carrera', def: 'martillo' },
  { id: 'rest', label: 'Intervalo: recuperá', group: 'carrera', def: 'largo' },
  { id: 'intervalsDone', label: 'Intervalos completos', group: 'carrera', def: 'victoria' },
  { id: 'gpsLost', label: 'Señal GPS perdida', group: 'carrera', def: 'largo' },
  { id: 'evacGo', label: 'Evacuación: largada', group: 'carrera', def: 'martillo' },
  { id: 'evacNear', label: 'Evacuación: la horda se acerca', group: 'carrera', def: 'triple' },
  { id: 'evacCritical', label: 'Evacuación: crítico', group: 'carrera', def: 'pulso' },
  { id: 'evacCaught', label: 'Evacuación: atrapado', group: 'carrera', def: 'sirena' },
  { id: 'evacExtract', label: 'Evacuación: extracción', group: 'carrera', def: 'victoria' },
  { id: 'evacSurge', label: 'Evacuación: la horda acelera', group: 'carrera', def: 'escalera' },
  { id: 'evacCheckpoint', label: 'Evacuación: punto de control', group: 'carrera', def: 'llegada' },
  { id: 'setDone', label: 'Serie hecha', group: 'entreno', def: 'corto' },
  { id: 'setGoal', label: 'Bloque completo', group: 'entreno', def: 'doble' },
  { id: 'routineGo', label: 'Rutina: empezá', group: 'entreno', def: 'doble' },
  { id: 'routineRest', label: 'Rutina: descanso', group: 'entreno', def: 'largo' },
  { id: 'alert', label: 'Aviso de falla', group: 'avisos', def: 'sirena' },
  { id: 'success', label: 'Logro / parche', group: 'avisos', def: 'escalera' },
  { id: 'confirm', label: 'Confirmación', group: 'avisos', def: 'corto' },
  { id: 'craving', label: 'Protocolo de antojo', group: 'avisos', def: 'martillo' },
  { id: 'water', label: 'Agua cargada', group: 'interfaz', def: 'corto' },
  { id: 'hold', label: 'Botón de mantener', group: 'interfaz', def: 'corto' },
  { id: 'tap', label: 'Click de botón', group: 'interfaz', def: 'toque' },
  { id: 'error', label: 'Error', group: 'interfaz', def: 'largo' },
] as const satisfies readonly { id: string; label: string; group: HapticGroup; def: PatternId }[];

export type HapticEvent = (typeof HAPTIC_EVENTS)[number]['id'];
const isHapticEvent = (v: unknown): v is HapticEvent => HAPTIC_EVENTS.some((e) => e.id === v);
export const eventDef = (id: HapticEvent) => HAPTIC_EVENTS.find((e) => e.id === id)!;

export type HapticGain = 'soft' | 'normal' | 'strong';
export const GAINS: readonly { value: HapticGain; label: string; k: number }[] = [
  { value: 'soft', label: 'Suave', k: 0.6 },
  { value: 'normal', label: 'Normal', k: 1 },
  { value: 'strong', label: 'Fuerte', k: 1.5 },
];
export const isHapticGain = (v: unknown): v is HapticGain => GAINS.some((g) => g.value === v);

export type HapticMap = Partial<Record<HapticEvent, PatternId>>;

/** Solo las reasignaciones válidas (lo demás queda en el patrón de fábrica). */
export function parseHapticMap(v: unknown): HapticMap {
  if (typeof v !== 'object' || v === null || Array.isArray(v)) return {};
  const out: HapticMap = {};
  for (const [k, p] of Object.entries(v)) if (isHapticEvent(k) && isPatternId(p)) out[k] = p;
  return out;
}

/** Patrón final en ms (vacío = no vibrar). La intensidad escala las vibraciones, no las pausas. */
export function resolvePattern(ev: HapticEvent, map: HapticMap, gain: HapticGain = 'normal'): number[] {
  const id = map[ev] ?? eventDef(ev).def;
  if (id === 'off') return [];
  const k = GAINS.find((g) => g.value === gain)?.k ?? 1;
  return PATTERNS[id].ms.map((ms, i) => (i % 2 === 0 ? Math.max(5, Math.round(ms * k)) : ms));
}

/** Duración total de un patrón (para la vista previa). */
export const patternMs = (ms: readonly number[]) => ms.reduce((a, b) => a + b, 0);
