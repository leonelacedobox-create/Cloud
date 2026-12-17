/**
 * Rutas que ensucian el historial: muy cortas (un toque sin querer), en vehículo (te olvidaste de cortar y subiste al
 * colectivo), con huecos largos de GPS o con mayoría de lecturas descartadas. Una carrera falsa infla las kcal del
 * presupuesto y los récords: eso es hacerse trampa.
 */
export type RouteIssue = 'short' | 'vehicle' | 'gaps' | 'quality';

export const SHORT_M = 300;
/** 10 s sostenidos a más de esto (32 km/h) no se corren. */
export const VEHICLE_MAX_MS = 9;
/** Promedio de más de 23 km/h: récord mundial de maratón es ~21. */
export const VEHICLE_AVG_MS = 6.5;
/** Huecos sin lecturas de más de esto cuentan como hueco. */
export const GAP_MS = 20_000;
export const QUALITY_MIN = 60;

export interface RouteFacts {
  distanceM: number;
  activeMs: number;
  maxSpeedMs: number;
  /** ms totales de huecos sin lecturas (≥ GAP_MS cada uno) */
  gapMs: number;
  /** % de lecturas válidas (null: sin dato) */
  quality: number | null;
  /** intervalos van por tiempo: lo corto no aplica */
  intervals: boolean;
}

export function checkRoute(f: RouteFacts): RouteIssue[] {
  const out: RouteIssue[] = [];
  if (!f.intervals && f.distanceM < SHORT_M) out.push('short');
  const avg = f.activeMs > 0 ? f.distanceM / (f.activeMs / 1000) : 0;
  if (f.maxSpeedMs > VEHICLE_MAX_MS || (f.distanceM >= 500 && avg > VEHICLE_AVG_MS)) out.push('vehicle');
  if (f.gapMs >= 60_000 && f.gapMs > f.activeMs * 0.25) out.push('gaps');
  if (f.quality !== null && f.quality < QUALITY_MIN) out.push('quality');
  return out;
}

/** Suma de huecos entre lecturas del mismo tramo (las pausas no cuentan). */
export function gapMsOf(points: readonly { e: number; s: number }[]): number {
  let gap = 0;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    if (a.s === b.s && b.e - a.e >= GAP_MS) gap += b.e - a.e;
  }
  return gap;
}

export const ISSUE_TEXT: Record<RouteIssue, string> = {
  short: `Menos de ${SHORT_M} m: no es una carrera.`,
  vehicle: 'Velocidad de vehículo (más de 32 km/h sostenidos o promedio imposible): ¿te olvidaste de cortar?',
  gaps: 'Más de un cuarto del tiempo sin señal GPS: la distancia está adivinada.',
  quality: `Menos del ${QUALITY_MIN} % de lecturas válidas: distancia poco confiable.`,
};

/** Las que bloquean el guardado automático (el resto sólo avisa). */
export const BLOCKING: readonly RouteIssue[] = ['vehicle'];
