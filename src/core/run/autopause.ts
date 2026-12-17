import { haversine } from '@/core/gps/geo';
import type { GeoFix } from '@/core/gps/types';

export interface AutoPauseCfg {
  /** por debajo: frenado (m/s). 0.9 m/s ≈ 3.2 km/h */
  stopSpeed: number;
  /** por encima: en movimiento otra vez (m/s). 1.6 m/s ≈ 5.8 km/h */
  goSpeed: number;
  stopAfterMs: number;
  goAfterMs: number;
}

export const DEFAULT_AUTOPAUSE: AutoPauseCfg = { stopSpeed: 0.9, goSpeed: 1.6, stopAfterMs: 5000, goAfterMs: 2000 };

export interface Detector {
  window: GeoFix[]; // lecturas crudas recientes (≤ 10 s)
  slowSince: number | null;
  fastSince: number | null;
}

export const newDetector = (): Detector => ({ window: [], slowSince: null, fastSince: null });

/** Velocidad estimada: Doppler del dispositivo si existe, si no desplazamiento sobre la ventana. */
export function speedEstimate(w: readonly GeoFix[]): number | null {
  const good = w.filter((f) => f.acc <= 30);
  if (!good.length) return null;
  const doppler = good.slice(-3).map((f) => f.speed).filter((v): v is number => v !== null);
  if (doppler.length) return [...doppler].sort((a, b) => a - b)[Math.floor(doppler.length / 2)]!;
  if (good.length < 2) return null;
  const a = good[0]!;
  const b = good[good.length - 1]!;
  const dt = (b.t - a.t) / 1000;
  return dt >= 3 ? haversine(a, b) / dt : null;
}

export type AutoAction = { type: 'pause' | 'resume'; at: number } | null;

/**
 * Procesa una lectura. `mode` = 'running' (puede auto-pausar) o 'auto' (auto-pausado: puede reanudar).
 * `at` es retroactivo: el momento en que realmente se frenó/arrancó.
 */
export function detect(d: Detector, f: GeoFix, mode: 'running' | 'auto', cfg: AutoPauseCfg = DEFAULT_AUTOPAUSE): { d: Detector; action: AutoAction } {
  const window = [...d.window, f].filter((x) => f.t - x.t <= 10_000);
  const v = speedEstimate(window.filter((x) => f.t - x.t <= 5_000));
  let { slowSince, fastSince } = d;
  if (v === null) return { d: { window, slowSince, fastSince }, action: null };

  slowSince = v < cfg.stopSpeed ? (slowSince ?? f.t) : null;
  fastSince = v > cfg.goSpeed ? (fastSince ?? f.t) : null;

  let action: AutoAction = null;
  if (mode === 'running' && slowSince !== null && f.t - slowSince >= cfg.stopAfterMs) {
    action = { type: 'pause', at: slowSince };
    slowSince = null;
  } else if (mode === 'auto' && fastSince !== null && f.t - fastSince >= cfg.goAfterMs) {
    action = { type: 'resume', at: fastSince };
    fastSince = null;
  }
  return { d: { window, slowSince, fastSince }, action };
}
