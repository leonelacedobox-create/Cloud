import type { RunStatus } from '@/core/run/engine';

/** «0.0.58-1a2b3c4d» → «0.0.58» (el hash sólo sirve para invalidar caché). */
export const swLabel = (v: string | null | undefined): string | null => (v ? (v.split('-')[0] ?? v) : null);

/** Nunca recargar en medio de una carrera: se perdería el GPS en vivo. */
export const updateAllowed = (runStatus: RunStatus): boolean =>
  runStatus === 'idle' || runStatus === 'finished';

/** Cada cuánto preguntar por una versión nueva mientras la app está abierta. */
export const UPDATE_CHECK_MS = 30 * 60 * 1000;
