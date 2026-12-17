/** Lectura GPS normalizada. */
export interface GeoFix {
  lat: number;
  lon: number;
  t: number; // ms epoch
  acc: number; // precisión horizontal (m, radio 68%)
  alt: number | null;
  speed: number | null; // m/s reportada por el dispositivo
}

export function fromPosition(p: GeolocationPosition): GeoFix {
  const c = p.coords;
  return {
    lat: c.latitude,
    lon: c.longitude,
    t: p.timestamp || Date.now(),
    acc: c.accuracy,
    alt: c.altitude ?? null,
    speed: c.speed !== null && Number.isFinite(c.speed) && c.speed >= 0 ? c.speed : null,
  };
}
