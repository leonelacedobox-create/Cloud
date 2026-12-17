import { daysBetween, type DayKey } from '@/core/time/dates';
import { KCAL_PER_KG } from './deficit';
import { dec } from '@/core/format/number';

/** Ventana del detector: 48 h (hasta 2 días de calendario entre pesajes). */
export const FALSE_DROP_DAYS = 2;
/** Una bajada así de rápida es sospechosa: ≥ 1 kg o ≥ 1 % del peso, lo que sea mayor. */
export const FALSE_DROP_MIN_KG = 1;
export const FALSE_DROP_PCT = 0.01;
/** Déficit diario tope razonable para calcular cuánto puede ser grasa de verdad. */
export const MAX_DEFICIT_KCAL = 1200;

export interface FalseDrop {
  from: DayKey;
  to: DayKey;
  days: number;
  dropKg: number;
  /** grasa máxima creíble en ese lapso */
  fatKg: number;
  /** el resto: agua y glucógeno, vuelve */
  waterKg: number;
}

interface Point {
  date: DayKey;
  kg: number;
}

/**
 * Falsa baja: el último pesaje cae demasiado respecto de otro de hace 1–2 días. En 48 h no se pierde 1 kg de grasa:
 * es agua y glucógeno (menos sal, menos carbohidratos, más pis). Se avisa para que no festejes ni aflojes.
 */
export function falseDrop(points: readonly Point[]): FalseDrop | null {
  const last = points[points.length - 1];
  if (!last) return null;
  let best: FalseDrop | null = null;
  for (let i = points.length - 2; i >= 0; i--) {
    const p = points[i]!;
    const days = daysBetween(p.date, last.date);
    if (days < 1) continue;
    if (days > FALSE_DROP_DAYS) break;
    const dropKg = Math.round((p.kg - last.kg) * 10) / 10;
    if (dropKg < Math.max(FALSE_DROP_MIN_KG, p.kg * FALSE_DROP_PCT)) continue;
    if (best && dropKg <= best.dropKg) continue;
    const fatKg = Math.round(((MAX_DEFICIT_KCAL * days) / KCAL_PER_KG) * 10) / 10;
    best = { from: p.date, to: last.date, days, dropKg, fatKg, waterKg: Math.round((dropKg - fatKg) * 10) / 10 };
  }
  return best;
}

export const falseDropText = (f: FalseDrop) => {
  const n = (v: number) => dec(v);
  return {
    title: 'Falsa baja',
    body: `−${n(f.dropKg)} kg en ${f.days * 24} h. Grasa real: como mucho ${n(f.fatKg)} kg. El resto (${n(f.waterKg)} kg) es agua y glucógeno: vuelve. No festejes, no aflojes.`,
  };
};
