/**
 * Protocolo de Evacuación (add-on, C2 0.0.100): configuración de la persecución.
 * La horda sale detrás del operador a velocidad fija; el helicóptero espera adelante. Acá solo vive el formato
 * guardado, con sus valores por defecto y sus topes: lo que llegue roto, de otra versión o a mano, se corrige solo.
 */

interface Range {
  min: number;
  max: number;
  step: number;
  def: number;
}

/** Velocidad de la horda: 4 km/h (15:00/km, caminata) a 16 km/h (3:45/km). Por defecto 7,5 km/h = 8:00/km. */
export const HORDE_KMH: Range = { min: 4, max: 16, step: 0.5, def: 7.5 };
/** Distancia al punto de extracción. */
export const EXTRACT_KM: Range = { min: 1, max: 21, step: 0.5, def: 3 };
/** Ventaja inicial sobre la horda: nunca por debajo de 100 m (bajo 50 m ya es zona crítica). */
export const LEAD_M: Range = { min: 100, max: 1000, step: 50, def: 300 };

export interface EvacConfig {
  extractionDistanceKm: number;
  hordeSpeedKmh: number;
  initialLeadMeters: number;
  /** oleadas: la horda acelera por tramos */
  surgeEnabled: boolean;
  /** sin radar: el HUD no muestra la distancia exacta, solo la voz y el sonido */
  noRadarMode: boolean;
  /** si te atrapan, se anota deuda de km (los km reales cuentan igual) */
  debtOnCaught: boolean;
}

export interface EvacState {
  config: EvacConfig;
}

export const DEFAULT_EVAC: EvacConfig = {
  extractionDistanceKm: EXTRACT_KM.def,
  hordeSpeedKmh: HORDE_KMH.def,
  initialLeadMeters: LEAD_M.def,
  surgeEnabled: false,
  noRadarMode: false,
  debtOnCaught: false,
};

/** Número dentro del rango y en su paso; cualquier otra cosa vuelve al valor por defecto. */
function inRange(v: unknown, r: Range): number {
  if (typeof v !== 'number' || !Number.isFinite(v)) return r.def;
  const n = Math.round(v / r.step) * r.step;
  return Math.round(Math.min(r.max, Math.max(r.min, n)) * 100) / 100;
}

const flag = (v: unknown, def: boolean) => (typeof v === 'boolean' ? v : def);
const isObj = (d: unknown): d is Record<string, unknown> => typeof d === 'object' && d !== null && !Array.isArray(d);

/** Campo por campo: lo que falta o está roto toma el valor por defecto; lo que no se conoce se descarta. */
export function normalizeEvac(d: unknown): EvacConfig {
  const c = isObj(d) ? d : {};
  return {
    extractionDistanceKm: inRange(c.extractionDistanceKm, EXTRACT_KM),
    hordeSpeedKmh: inRange(c.hordeSpeedKmh, HORDE_KMH),
    initialLeadMeters: inRange(c.initialLeadMeters, LEAD_M),
    surgeEnabled: flag(c.surgeEnabled, DEFAULT_EVAC.surgeEnabled),
    noRadarMode: flag(c.noRadarMode, DEFAULT_EVAC.noRadarMode),
    debtOnCaught: flag(c.debtOnCaught, DEFAULT_EVAC.debtOnCaught),
  };
}

/** Lectura del almacén: un objeto (aunque venga incompleto) se repara; otra cosa es dato dañado. */
export function parseEvac(d: unknown): EvacState | null {
  if (!isObj(d)) return null;
  return { config: normalizeEvac(d.config) };
}

/** Segundos por km a la velocidad de la horda: el ritmo mínimo para no perder terreno. */
export const hordePaceS = (c: EvacConfig) => 3600 / c.hordeSpeedKmh;

/** Segundos hasta el helicóptero corriendo justo al ritmo de la horda (la ventaja ni crece ni se achica). */
export const extractAtHordeS = (c: EvacConfig) => (c.extractionDistanceKm / c.hordeSpeedKmh) * 3600;

/** Segundos hasta que la horda cierra la ventaja inicial si te quedás quieto. */
export const caughtStandingS = (c: EvacConfig) => c.initialLeadMeters / (c.hordeSpeedKmh / 3.6);
