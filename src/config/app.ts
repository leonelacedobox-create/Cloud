/** Configuración global. Cambiar el nombre clave acá y en index.html <title>. */
export const APP_NAME = 'DEFICIT//OS';

/** Versión actual: se toma de package.json en tiempo de build. */
export const APP_VERSION: string = __APP_VERSION__;

/** Campaña de desarrollo (package.json → campaign). Cada campaña reinicia el contador en 0.0.1. */
export const APP_CAMPAIGN: number = __APP_CAMPAIGN__;

/** Prefijo de todas las claves de localStorage (evita choques con otras apps del mismo origen). */
export const STORAGE_PREFIX = 'dos:';

export const STORAGE_KEYS = {
  boot: `${STORAGE_PREFIX}boot`,
  ui: `${STORAGE_PREFIX}ui`,
  profile: `${STORAGE_PREFIX}profile`,
  weights: `${STORAGE_PREFIX}weights`,
  photos: `${STORAGE_PREFIX}photos`,
  days: `${STORAGE_PREFIX}days`,
  settings: `${STORAGE_PREFIX}settings`,
  runs: `${STORAGE_PREFIX}runs`,
  activeRun: `${STORAGE_PREFIX}activeRun`,
  ledger: `${STORAGE_PREFIX}ledger`,
  foods: `${STORAGE_PREFIX}foods`,
  strength: `${STORAGE_PREFIX}strength`,
  cravings: `${STORAGE_PREFIX}cravings`,
  events: `${STORAGE_PREFIX}events`,
  phrases: `${STORAGE_PREFIX}phrases`,
  campaign: `${STORAGE_PREFIX}campaign`,
  measures: `${STORAGE_PREFIX}measures`,
  workouts: `${STORAGE_PREFIX}workouts`,
  activeRoutine: `${STORAGE_PREFIX}activeRoutine`,
  plan: `${STORAGE_PREFIX}plan`,
  caffeine: `${STORAGE_PREFIX}caffeine`,
  pains: `${STORAGE_PREFIX}pains`,
  gallery: `${STORAGE_PREFIX}gallery`,
  /** add-on Protocolo de Evacuación: su configuración (C2 0.0.100) */
  evac: `${STORAGE_PREFIX}evac`,
  /** modo simulación activo (los datos reales esperan en la bóveda) */
  sim: `${STORAGE_PREFIX}sim`,
} as const;
