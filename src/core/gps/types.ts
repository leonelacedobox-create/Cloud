/** Lectura GPS normalizada. */
export interface GeoFix {
  lat: number;
  lon: number;
  t: number; // ms epoch
  acc: number; // precisión horizontal (m, radio 68%)
  alt: number | null;
  speed: number | null; // m/s reportada por el dispositivo
}

/**
 * Más de esto entre la hora de la lectura y la del teléfono: la del GPS no es confiable. Hay Android y WebViews que
 * la entregan desfasada (horas, un día, microsegundos). Con la hora atrasada todo el tramo quedaba con el mismo
 * tiempo transcurrido (sin ritmo, parciales en 0) y «sin señal» encendido para siempre.
 */
export const MAX_CLOCK_SKEW_MS = 30_000;

/** Hora de la lectura: la del GPS si es creíble; si no, la del teléfono al recibirla. */
export const fixTime = (timestamp: number, now: number) =>
  Number.isFinite(timestamp) && timestamp > 0 && Math.abs(timestamp - now) <= MAX_CLOCK_SKEW_MS ? timestamp : now;

export function fromPosition(p: GeolocationPosition, now: number = Date.now()): GeoFix {
  const c = p.coords;
  return {
    lat: c.latitude,
    lon: c.longitude,
    t: fixTime(p.timestamp, now),
    acc: c.accuracy,
    alt: c.altitude ?? null,
    speed: c.speed !== null && Number.isFinite(c.speed) && c.speed >= 0 ? c.speed : null,
  };
}
