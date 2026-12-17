import { kcalFromTrack } from './calories';
import { elevation } from './elevation';
import { movingMs } from './moving';
import { avgPace, type RunState, type TrackPoint } from './engine';
import { dec, int } from '@/core/format/number';

/**
 * Velocidad máxima sostenida (m/s) sobre ventanas de ≥ windowMs de tiempo activo
 * dentro del mismo tramo. Evita picos falsos de una sola lectura.
 */
export function maxSpeed(points: readonly TrackPoint[], windowMs = 10_000): number {
  let best = 0;
  let i = 0;
  for (let j = 1; j < points.length; j++) {
    const pj = points[j]!;
    if (points[i]!.s !== pj.s) i = j; // nuevo tramo
    while (i < j - 1 && pj.e - points[i + 1]!.e >= windowMs && points[i + 1]!.s === pj.s) i++;
    const pi = points[i]!;
    const de = pj.e - pi.e;
    if (de >= windowMs && pi.s === pj.s) best = Math.max(best, (pj.d - pi.d) / (de / 1000));
  }
  return best;
}

export interface RunSummary {
  startedAt: number;
  endedAt: number;
  durationMs: number;
  distanceM: number;
  avgPaceS: number | null;
  maxSpeedMs: number;
  kcal: number;
  pauses: number;
  /** tiempo en movimiento (ms); null si no hay ruta (registro manual) */
  movingMs: number | null;
  /** desnivel (m); null sin altitud confiable */
  elevGainM: number | null;
  elevLossM: number | null;
}

export function summarize(s: RunState, kg: number): RunSummary {
  const el = elevation(s.points);
  return {
    startedAt: s.startedAt ?? 0,
    endedAt: s.endedAt ?? s.startedAt ?? 0,
    durationMs: s.activeMs,
    distanceM: s.distanceM,
    avgPaceS: avgPace(s.distanceM, s.activeMs),
    maxSpeedMs: maxSpeed(s.points),
    kcal: kcalFromTrack(s.points, kg),
    pauses: s.segment,
    movingMs: s.points.length > 1 ? movingMs(s.points) : null,
    elevGainM: el?.gainM ?? null,
    elevLossM: el?.lossM ?? null,
  };
}

/** Veredicto del sistema sobre la sesión. */
export function verdict(sum: RunSummary): { tone: 'ok' | 'active' | 'alert'; text: string } {
  const km = sum.distanceM / 1000;
  const fatG = Math.round(sum.kcal / 7.7);
  if (km < 1) return { tone: 'alert', text: `${dec(km, 2)} km. Eso no fue una carrera, fue un paseo. Mañana el doble.` };
  if (km < 3) return { tone: 'active', text: `${int(sum.kcal)} kcal borradas (≈${fatG} g de grasa). Mínimo aceptable. No te acostumbres.` };
  return { tone: 'ok', text: `${int(sum.kcal)} kcal borradas (≈${fatG} g de grasa). Cumplido. Repetilo mañana.` };
}
