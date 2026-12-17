import { haversine, type LatLon } from './geo';
import type { GeoFix } from './types';

export interface FilterConfig {
  /** Precisión peor que esto se descarta (m). */
  maxAccuracyM: number;
  /** Velocidad imposible para un humano corriendo (m/s). 11 m/s ≈ 1:31 min/km. */
  maxSpeedMs: number;
  /** Desplazamiento mínimo: por debajo es ruido de antena estando quieto. */
  minStepM: number;
  /** Tras N saltos seguidos, el ancla era la mala: se re-ancla sin sumar distancia. */
  reanchorAfter: number;
}

export const DEFAULT_FILTER: FilterConfig = { maxAccuracyM: 30, maxSpeedMs: 11, minStepM: 2, reanchorAfter: 5 };

export type RejectReason = 'accuracy' | 'stale' | 'speed' | 'jitter';

export type Verdict = { accept: true; stepM: number } | { accept: false; reason: RejectReason; stepM: number };

/** Decide si una lectura entra en la ruta, relativa al último punto aceptado. */
export function evaluateFix(anchor: (LatLon & { t: number }) | null, f: GeoFix, cfg: FilterConfig = DEFAULT_FILTER): Verdict {
  if (!Number.isFinite(f.lat) || !Number.isFinite(f.lon) || f.acc > cfg.maxAccuracyM) return { accept: false, reason: 'accuracy', stepM: 0 };
  if (!anchor) return { accept: true, stepM: 0 };
  if (f.t <= anchor.t) return { accept: false, reason: 'stale', stepM: 0 };
  const stepM = haversine(anchor, f);
  const speed = stepM / ((f.t - anchor.t) / 1000);
  if (speed > cfg.maxSpeedMs) return { accept: false, reason: 'speed', stepM };
  // Umbral de ruido adaptativo: con peor precisión hace falta moverse más.
  if (stepM < Math.max(cfg.minStepM, f.acc * 0.4)) return { accept: false, reason: 'jitter', stepM };
  return { accept: true, stepM };
}
