import { dec } from '@/core/format/number';
const p2 = (n: number) => String(n).padStart(2, '0');

/** ms → "M:SS" o "H:MM:SS". */
export function fmtDuration(ms: number): string {
  const s = Math.max(0, Math.floor(ms / 1000));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const sec = s % 60;
  return h > 0 ? `${h}:${p2(m)}:${p2(sec)}` : `${p2(m)}:${p2(sec)}`;
}

/** seg/km → "M:SS". Ritmos absurdos (>30 min/km) se muestran como "--:--". */
export function fmtPace(secPerKm: number | null): string {
  if (secPerKm === null || !Number.isFinite(secPerKm) || secPerKm <= 0 || secPerKm > 1800) return '--:--';
  const s = Math.round(secPerKm);
  return `${Math.floor(s / 60)}:${p2(s % 60)}`;
}

export const fmtKm = (m: number, d = 2) => dec(m / 1000, d);

/** m/s → km/h */
export const kmh = (ms: number) => ms * 3.6;

/** Velocidad media (km/h) de una distancia en un tiempo; null con menos de 50 m (igual que el ritmo). */
export const avgKmh = (distanceM: number, ms: number): number | null => (distanceM >= 50 && ms > 0 ? (distanceM / (ms / 1000)) * 3.6 : null);
/** Ritmo (s/km) → km/h. */
export const paceToKmh = (paceS: number | null): number | null => (paceS !== null && paceS > 0 && Number.isFinite(paceS) ? 3600 / paceS : null);
export const fmtKmh = (v: number | null) => (v === null || !Number.isFinite(v) || v <= 0 || v > 60 ? '--,-' : dec(v));

export type SpeedUnit = 'pace' | 'kmh';
/** Ritmo en la unidad elegida: «5:40» o «10.6». */
export const fmtSpeed = (paceS: number | null, unit: SpeedUnit) => (unit === 'kmh' ? fmtKmh(paceToKmh(paceS)) : fmtPace(paceS));
export const speedUnitLabel = (unit: SpeedUnit) => (unit === 'kmh' ? 'KM/H' : '/KM');

/** "M:SS" o "MM:SS" → seg; null si no parsea. */
export function parsePace(s: string): number | null {
  const m = /^(\d{1,2}):([0-5]\d)$/.exec(s.trim());
  if (!m) return null;
  const v = Number(m[1]) * 60 + Number(m[2]);
  return v > 0 ? v : null;
}

/** "45" (min) · "45:30" (min:seg) · "1:05:00" (h:min:seg) → ms. */
export function parseDuration(s: string): number | null {
  const t = s.trim();
  if (/^\d{1,3}$/.test(t)) return Number(t) * 60_000 || null;
  const m2 = /^(\d{1,3}):([0-5]\d)$/.exec(t);
  if (m2) return (Number(m2[1]) * 60 + Number(m2[2])) * 1000 || null;
  const m3 = /^(\d{1,2}):([0-5]\d):([0-5]\d)$/.exec(t);
  if (m3) return (Number(m3[1]) * 3600 + Number(m3[2]) * 60 + Number(m3[3])) * 1000 || null;
  return null;
}
