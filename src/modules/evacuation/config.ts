import { isStoryChoice, type StoryChoice } from './story';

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
  /** sonido de la horda: latido y horda sintetizada (o la pista local); la voz sigue «Voz» de la carrera (C2 0.0.103) */
  ambience: boolean;
  /** puntos de control al 25, 50 y 75 % del camino: cada uno aleja a la horda (C2 0.0.105) */
  checkpoints: boolean;
  /** carga pesada: contra la horda tu velocidad cuenta al 90 % (C2 0.0.105) */
  heavyLoad: boolean;
  /** extracción caliente: en el último tramo la horda acelera (C2 0.0.105) */
  hotExtraction: boolean;
  /** panel de prueba en el simulacro: frenesí, corte de GPS y voz a mano (C2 0.0.105) */
  qaPanel: boolean;
  // ── Voz de la base (C2 0.0.107) ──
  /** parte de situación cada tantos minutos: distancia a la horda, lo ganado o perdido y lo que falta (0: no) */
  reportEveryMin: number;
  /** apoyo: frases de aliento y técnica cada 2 a 4 min, según cómo venís */
  support: boolean;
  /** historia por la radio: una fija, «auto» (rotan) u «off»; la evacuación en curso guarda la que tocó */
  story: StoryChoice;
}

/** Cada cuántos minutos el parte de situación (0: apagado). */
export const REPORT_MIN = [0, 1, 2, 3, 5, 10] as const;

export const DEFAULT_EVAC: EvacConfig = {
  extractionDistanceKm: EXTRACT_KM.def,
  hordeSpeedKmh: HORDE_KMH.def,
  initialLeadMeters: LEAD_M.def,
  surgeEnabled: false,
  noRadarMode: false,
  debtOnCaught: false,
  ambience: true,
  checkpoints: false,
  heavyLoad: false,
  hotExtraction: false,
  qaPanel: false,
  reportEveryMin: 3,
  support: true,
  story: 'auto',
};

/** Número dentro del rango y en su paso; cualquier otra cosa vuelve al valor por defecto. */
function inRange(v: unknown, r: Range): number {
  if (typeof v !== 'number' || !Number.isFinite(v)) return r.def;
  const n = Math.round(v / r.step) * r.step;
  return Math.round(Math.min(r.max, Math.max(r.min, n)) * 100) / 100;
}

const flag = (v: unknown, def: boolean) => (typeof v === 'boolean' ? v : def);
export const isObj = (d: unknown): d is Record<string, unknown> => typeof d === 'object' && d !== null && !Array.isArray(d);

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
    ambience: flag(c.ambience, DEFAULT_EVAC.ambience),
    checkpoints: flag(c.checkpoints, DEFAULT_EVAC.checkpoints),
    heavyLoad: flag(c.heavyLoad, DEFAULT_EVAC.heavyLoad),
    hotExtraction: flag(c.hotExtraction, DEFAULT_EVAC.hotExtraction),
    qaPanel: flag(c.qaPanel, DEFAULT_EVAC.qaPanel),
    reportEveryMin: (REPORT_MIN as readonly unknown[]).includes(c.reportEveryMin) ? (c.reportEveryMin as number) : DEFAULT_EVAC.reportEveryMin,
    support: flag(c.support, DEFAULT_EVAC.support),
    story: isStoryChoice(c.story) ? c.story : DEFAULT_EVAC.story,
  };
}

// ── Reglas de los extras (C2 0.0.105) ──

/** Carga pesada: contra la horda, tu velocidad cuenta al 90 % (las kcal y los km del historial no cambian). */
export const LOAD_FACTOR = 0.9;
/** Frenesí (con «Oleadas»): la horda corre un 35 % más rápido durante 40 s. */
export const FRENZY_X = 1.35;
export const FRENZY_S = 40;
/** Extracción caliente: en el último tramo la horda corre un 25 % más rápido (con un frenesí encima, manda el más fuerte). */
export const HOT_X = 1.25;
/** Puntos de control: al 25, 50 y 75 % del camino; cada uno suma 50 m de ventaja (un señuelo que distrae a la horda). */
export const CHECKPOINTS = [0.25, 0.5, 0.75] as const;
export const CHECKPOINT_BONUS_M = 50;

/** Último tramo de la extracción caliente (m): 500 m, o el último 20 % si el camino es corto (así no cae encima del
 * punto de control del 75 %). */
export const hotZoneM = (c: EvacConfig) => Math.min(500, c.extractionDistanceKm * 200);
/** Distancia (m desde el «ya») del punto de control `i` (0, 1, 2). */
export const checkpointM = (c: EvacConfig, i: number) => c.extractionDistanceKm * 1000 * (CHECKPOINTS[i] ?? 1);

/** Velocidad real que hace falta para no perder terreno (km/h): la de la horda, o más con carga pesada. */
export const needKmh = (c: EvacConfig) => c.hordeSpeedKmh / (c.heavyLoad ? LOAD_FACTOR : 1);

/** Segundos por km a la velocidad de la horda. */
export const hordePaceS = (c: EvacConfig) => 3600 / c.hordeSpeedKmh;
/** El ritmo mínimo para no perder terreno (s/km): el de la horda, más rápido con carga pesada. */
export const minPaceS = (c: EvacConfig) => 3600 / needKmh(c);

/** Segundos hasta el helicóptero corriendo justo al ritmo mínimo (la ventaja ni crece ni se achica). */
export const extractAtHordeS = (c: EvacConfig) => (c.extractionDistanceKm / needKmh(c)) * 3600;

/** Segundos hasta que la horda cierra la ventaja inicial si te quedás quieto. */
export const caughtStandingS = (c: EvacConfig) => c.initialLeadMeters / (c.hordeSpeedKmh / 3.6);
