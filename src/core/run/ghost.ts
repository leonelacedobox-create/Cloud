/**
 * Liebre virtual a ritmo constante `targetPaceS` (seg/km).
 * Devuelve segundos de diferencia: negativo = vas ADELANTE, positivo = vas ATRÁS.
 */
export function ghostDeltaS(distanceM: number, elapsedMs: number, targetPaceS: number): number {
  const ghostTimeAtMyDistance = (distanceM / 1000) * targetPaceS;
  return elapsedMs / 1000 - ghostTimeAtMyDistance;
}

/** Metros de ventaja (+) o atraso (−) respecto de la liebre. */
export function ghostGapM(distanceM: number, elapsedMs: number, targetPaceS: number): number {
  const ghostDistance = (elapsedMs / 1000 / targetPaceS) * 1000;
  return distanceM - ghostDistance;
}

export const fmtDelta = (s: number) => `${s > 0 ? '+' : s < 0 ? '−' : '±'}${Math.abs(Math.round(s))} S`;
