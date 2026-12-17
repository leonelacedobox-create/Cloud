import type { TrackPoint } from './engine';

/** kcal por kg por km corriendo (aprox. ACSM, independiente del ritmo). */
export const RUN_KCAL_KG_KM = 1.036;
/** Caminando el costo por km es ~la mitad. */
export const WALK_KCAL_KG_KM = 0.6;
/** Por debajo de 2 m/s (≈8:20 min/km) se considera caminata. */
export const WALK_SPEED_MS = 2;

export const runningKcal = (kg: number, km: number) => kg * km * RUN_KCAL_KG_KM;

/** kcal de una ruta: cada tramo se pondera según su velocidad (correr vs caminar). */
export function kcalFromTrack(points: readonly TrackPoint[], kg: number): number {
  let kcal = 0;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    const dd = b.d - a.d;
    if (dd <= 0) continue;
    const de = (b.e - a.e) / 1000;
    const speed = de > 0 ? dd / de : 0;
    kcal += kg * (dd / 1000) * (speed >= WALK_SPEED_MS ? RUN_KCAL_KG_KM : WALK_KCAL_KG_KM);
  }
  return kcal;
}
