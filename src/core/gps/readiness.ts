import { int } from '@/core/format/number';
/**
 * ¿Se puede largar? La precisión de UNA lectura no alcanza: el primer fix suele venir de antenas o wifi y miente.
 * Se exige una racha de lecturas buenas seguidas y que la última sea fresca.
 */
export type Readiness = 'off' | 'none' | 'stale' | 'poor' | 'settling' | 'ready';

/** Radio máximo (m) para largar: por encima se pierden metros en cada curva. */
export const READY_ACC_M = 20;
/** Lecturas buenas seguidas que hacen falta. */
export const READY_STREAK = 3;
/** Una lectura más vieja que esto ya no dice dónde estás. */
export const STALE_S = 10;

export interface ReadinessInput {
  /** GPS encendido (la pantalla lo pidió y no hay bloqueo). */
  on: boolean;
  acc: number | null;
  ageS: number | null;
  streak: number;
}

export function gpsReadiness({ on, acc, ageS, streak }: ReadinessInput): Readiness {
  if (!on) return 'off';
  if (acc === null || ageS === null) return 'none';
  if (ageS > STALE_S) return 'stale';
  if (acc > READY_ACC_M) return 'poor';
  if (streak < READY_STREAK) return 'settling';
  return 'ready';
}

export const READINESS_TONE: Record<Readiness, 'ok' | 'active' | 'alert' | 'dim'> = {
  off: 'dim',
  none: 'active',
  stale: 'alert',
  poor: 'alert',
  settling: 'active',
  ready: 'ok',
};

export function readinessText(r: Readiness, acc: number | null, streak: number): string {
  switch (r) {
    case 'off':
      return 'GPS en reposo';
    case 'none':
      return 'Sin lectura · buscando satélites';
    case 'stale':
      return 'Lectura vieja · esperá una nueva';
    case 'poor':
      return `±${int(acc ?? 0)} m · no largues: necesitás ≤${READY_ACC_M} m`;
    case 'settling':
      return `Afinando · ${Math.min(streak, READY_STREAK)}/${READY_STREAK} lecturas buenas`;
    case 'ready':
      return 'Listo para largar';
  }
}

/** Racha nueva tras una lectura. */
export const nextStreak = (prev: number, acc: number) => (acc <= READY_ACC_M ? prev + 1 : 0);
