const R = 6_371_008.8; // radio medio terrestre (m)
const rad = (d: number) => (d * Math.PI) / 180;

export interface LatLon {
  lat: number;
  lon: number;
}

/** Distancia haversine en metros. */
export function haversine(a: LatLon, b: LatLon): number {
  const dLat = rad(b.lat - a.lat);
  const dLon = rad(b.lon - a.lon);
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(rad(a.lat)) * Math.cos(rad(b.lat)) * Math.sin(dLon / 2) ** 2;
  return 2 * R * Math.asin(Math.min(1, Math.sqrt(h)));
}

/** Punto desplazado `m` metros hacia el norte/este (para simulaciones y tests). */
export function offset(p: LatLon, northM: number, eastM: number): LatLon {
  return {
    lat: p.lat + (northM / R) * (180 / Math.PI),
    lon: p.lon + (eastM / (R * Math.cos(rad(p.lat)))) * (180 / Math.PI),
  };
}
