import { offset, type LatLon } from '@/core/gps/geo';
import type { GeoFix } from '@/core/gps/types';

/** Genera lecturas en línea recta hacia el norte a velocidad constante (tests/simulador). */
export function straightRun(start: LatLon, t0: number, speedMs: number, seconds: number, everyS = 1, acc = 5): GeoFix[] {
  const out: GeoFix[] = [];
  for (let i = 0; i <= seconds; i += everyS) {
    const p = offset(start, speedMs * i, 0);
    out.push({ lat: p.lat, lon: p.lon, t: t0 + i * 1000, acc, alt: null, speed: speedMs });
  }
  return out;
}
