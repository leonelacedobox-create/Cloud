import type { TrackPoint } from './engine';

/** Debajo de esto (≈2,9 km/h) estás parado o esperando un semáforo, aunque el reloj siga. */
export const MOVING_MIN_MS = 0.8;

/**
 * Tiempo en movimiento: suma de los tramos entre lecturas a velocidad de marcha o más, dentro del mismo segmento.
 * El tiempo activo descuenta las pausas; éste además descuenta el tiempo parado sin pausar.
 */
export function movingMs(points: readonly TrackPoint[], minSpeed = MOVING_MIN_MS): number {
  let ms = 0;
  for (let k = 1; k < points.length; k++) {
    const a = points[k - 1]!;
    const b = points[k]!;
    if (a.s !== b.s) continue;
    const dt = b.e - a.e;
    if (dt <= 0) continue;
    if ((b.d - a.d) / (dt / 1000) >= minSpeed) ms += dt;
  }
  return ms;
}

export interface TimeBreakdown {
  totalMs: number;
  activeMs: number;
  movingMs: number;
  /** total − movimiento: pausas + tiempo parado con el reloj corriendo */
  stoppedMs: number;
  /** % del total en movimiento */
  movingPct: number;
}

export function timeBreakdown(totalMs: number, activeMs: number, moving: number): TimeBreakdown {
  const total = Math.max(totalMs, activeMs, moving, 0);
  const mov = Math.min(moving, activeMs);
  return { totalMs: total, activeMs, movingMs: mov, stoppedMs: Math.max(0, total - mov), movingPct: total > 0 ? Math.round((mov / total) * 100) : 0 };
}
