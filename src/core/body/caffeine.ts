import { isDayKey, type DayKey } from '@/core/time/dates';

/** Una toma de cafeína o estimulante. */
export interface Dose {
  id: string;
  ts: number;
  date: DayKey;
  mg: number;
  label: string;
  /** pre-entreno, comprimido o energizante: estimulante, no bebida común */
  stim?: boolean;
}

/** Valores de referencia por porción (aproximados: cada marca y cebada varía). */
export const PRESETS: readonly { id: string; label: string; mg: number; stim?: boolean }[] = [
  { id: 'espresso', label: 'Espresso', mg: 65 },
  { id: 'coffee', label: 'Café taza', mg: 95 },
  { id: 'mate', label: 'Mate', mg: 130 }, // ½ termo
  { id: 'tea', label: 'Té negro', mg: 45 },
  { id: 'cola', label: 'Cola 350 ml', mg: 35 },
  { id: 'energy', label: 'Energizante', mg: 80, stim: true },
  { id: 'preworkout', label: 'Pre-entreno', mg: 200, stim: true },
  { id: 'pill', label: 'Comprimido', mg: 100, stim: true },
];

/** Tope diario de referencia para adultos sanos (EFSA / FDA). */
export const DAILY_MAX_MG = 400;
/** Toma única que ya conviene no superar. */
export const SINGLE_MAX_MG = 200;
/** Vida media típica de la cafeína. */
export const HALF_LIFE_H = 5;
/** A la hora de dormir, por encima de esto el sueño se resiente. */
export const BED_MAX_MG = 50;
export const MAX_DOSE_MG = 1000;

/** Cafeína todavía activa en `at` (decaimiento exponencial). */
export function activeMg(doses: readonly Dose[], at: number): number {
  let mg = 0;
  for (const d of doses) {
    if (d.ts > at) continue;
    mg += d.mg * 0.5 ** ((at - d.ts) / (HALF_LIFE_H * 3_600_000));
  }
  return Math.round(mg);
}

export const dayMg = (doses: readonly Dose[], day: DayKey) => doses.reduce((a, d) => a + (d.date === day ? d.mg : 0), 0);

/** Momento de acostarse de `day` (HH:MM); si es antes de las 12, se entiende de madrugada del día siguiente. */
export function bedTs(day: DayKey, bedAt: string): number {
  const [h, m] = bedAt.split(':').map(Number) as [number, number];
  const d = new Date(`${day}T00:00:00`);
  d.setHours(h, m, 0, 0);
  if (h < 12) d.setDate(d.getDate() + 1);
  return d.getTime();
}

/** Hora límite: lo que tomes después llega a la cama con más de BED_MAX_MG (para una dosis de 100 mg). */
export function cutoffTs(day: DayKey, bedAt: string, mg = 100): number {
  // mg × 0,5^(t/HL) = BED_MAX → t = HL × log2(mg / BED_MAX)
  const h = mg <= BED_MAX_MG ? 0 : HALF_LIFE_H * Math.log2(mg / BED_MAX_MG);
  return bedTs(day, bedAt) - h * 3_600_000;
}

export type CafLevel = 'none' | 'ok' | 'high' | 'over';
export function cafLevel(totalMg: number): CafLevel {
  if (totalMg <= 0) return 'none';
  if (totalMg > DAILY_MAX_MG) return 'over';
  if (totalMg > DAILY_MAX_MG * 0.75) return 'high';
  return 'ok';
}

/** Aviso al cargar una toma (null si está todo en orden). */
export function doseWarning(o: { mg: number; ts: number; dayTotalBefore: number; bedMg: number; afterCutoff: boolean }): string | null {
  const total = o.dayTotalBefore + o.mg;
  if (total > DAILY_MAX_MG) return `${total} mg hoy: pasaste el tope de ${DAILY_MAX_MG}. Corazón acelerado no es rendimiento.`;
  if (o.mg > SINGLE_MAX_MG) return `${o.mg} mg de una: más de ${SINGLE_MAX_MG} juntos es pedir taquicardia.`;
  if (o.afterCutoff && o.bedMg > BED_MAX_MG) return `A la hora de dormir vas a tener ${o.bedMg} mg encima. Esta noche se duerme peor.`;
  return null;
}

export function parseDose(v: unknown): Dose | null {
  const r = v as Partial<Dose> | null;
  if (!r || typeof r.id !== 'string' || typeof r.ts !== 'number' || !Number.isFinite(r.ts) || !isDayKey(r.date)) return null;
  if (typeof r.mg !== 'number' || !(r.mg > 0) || r.mg > MAX_DOSE_MG) return null;
  return { id: r.id, ts: r.ts, date: r.date, mg: Math.round(r.mg), label: typeof r.label === 'string' ? r.label.slice(0, 40) : 'Cafeína', ...(r.stim === true ? { stim: true } : {}) };
}

/** Días seguidos (terminando ayer) sin estimulantes fuertes, desde que empezaste a registrar. */
export function cleanStimDays(doses: readonly Dose[], today: DayKey, addDays: (k: DayKey, n: number) => DayKey): number {
  if (!doses.length) return 0;
  const first = doses.reduce((a, d) => (d.date < a ? d.date : a), doses[0]!.date);
  const stimDays = new Set(doses.filter((d) => d.stim).map((d) => d.date));
  let n = 0;
  for (let i = 1; i <= 365; i++) {
    const d = addDays(today, -i);
    if (d < first || stimDays.has(d)) break;
    n++;
  }
  return n;
}
