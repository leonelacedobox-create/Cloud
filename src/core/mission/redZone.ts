import { ON_TRACK_KG, kmToBurn } from './messages';

export type ZoneLevel = 'off' | 'red' | 'critical';

export interface RedZone {
  level: ZoneLevel;
  /** kg sobre la curva ideal (0 si no está en zona roja) */
  kg: number;
  /** km de carrera que equivalen al exceso */
  km: number;
}

/** Desde este exceso sobre la curva la zona roja pasa a crítica. */
export const CRITICAL_KG = 2;

/**
 * Zona Roja: el peso real está por encima de la curva ideal (más allá del margen de balanza).
 * Misión cumplida o vencida no entra: ya no hay curva que seguir.
 */
export function redZone(o: { deviationKg: number; currentKg: number; accomplished: boolean; expired: boolean }): RedZone {
  if (o.accomplished || o.expired || !(o.deviationKg > ON_TRACK_KG)) return { level: 'off', kg: 0, km: 0 };
  const kg = Math.round(o.deviationKg * 100) / 100;
  return { level: kg >= CRITICAL_KG ? 'critical' : 'red', kg, km: kmToBurn(kg, o.currentKg) };
}

export function redZoneText(z: RedZone): { title: string; body: string } {
  const kg = z.kg.toFixed(2).replace('.', ',');
  const km = z.km.toFixed(1).replace('.', ',');
  if (z.level === 'critical') return { title: 'Zona roja crítica', body: `+${kg} kg sobre la curva. La misión se cae. Equivale a ${km} km de trote: déficit total hasta volver a la línea.` };
  return { title: 'Zona roja', body: `+${kg} kg sobre la curva ideal. Equivale a ${km} km de trote. Déficit sin margen hasta volver a la línea.` };
}
