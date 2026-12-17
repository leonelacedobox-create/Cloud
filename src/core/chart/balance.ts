import { addDays, daysBetween, type DayKey } from '@/core/time/dates';

export const KCAL_PER_KG = 7700;
/** Diferencia teórico vs. real (kg) a partir de la cual se interpreta. */
export const BAL_GAP_KG = 0.8;
export const BAL_MIN_LOGGED = 10;

export interface EnergyDay {
  day: DayKey;
  logged: boolean;
  eaten: number;
  /** límite del plan (kcal) */
  limit: number;
  /** kcal quemadas entrenando */
  burned: number;
  /** gasto diario sin entrenamiento (kcal) */
  tdee: number;
}

export interface BalanceBar {
  i: number;
  day: DayKey;
  /** comido − (límite + quemado); null = sin registro. Negativo = bajo el límite. */
  excess: number | null;
  /** déficit energético real del día: gasto + quemado − comido (null sin registro) */
  deficit: number | null;
  eaten: number;
  limit: number;
  burned: number;
  today: boolean;
}

export type BalanceVerdict = 'consistent' | 'underreport' | 'ahead';

export interface Balance {
  from: DayKey;
  bars: BalanceBar[];
  loggedDays: number;
  unloggedDays: number;
  overDays: number;
  /** kg teóricos según lo anotado (negativo = pérdida) */
  theoKg: number;
  /** kg reales en el mismo período (null si no hay pesajes) */
  realKg: number | null;
  verdict: BalanceVerdict | null;
  yMin: number;
  yMax: number;
}

/** Balance diario respecto del límite del plan + comparación teórico vs. real. */
export function balanceSeries(days: readonly EnergyDay[], today: DayKey, realKg: number | null): Balance {
  const from = days[0]?.day ?? today;
  const bars: BalanceBar[] = days.map((d) => ({
    i: daysBetween(from, d.day),
    day: d.day,
    excess: d.logged ? Math.round(d.eaten - (d.limit + d.burned)) : null,
    deficit: d.logged ? Math.round(d.tdee + d.burned - d.eaten) : null,
    eaten: d.eaten,
    limit: d.limit,
    burned: d.burned,
    today: d.day === today,
  }));
  // hoy no cuenta para el veredicto: el día no terminó
  const closed = bars.filter((b) => !b.today);
  const logged = closed.filter((b) => b.excess !== null);
  const theoKg = -logged.reduce((s, b) => s + (b.deficit ?? 0), 0) / KCAL_PER_KG;
  let verdict: BalanceVerdict | null = null;
  if (realKg !== null && logged.length >= BAL_MIN_LOGGED) {
    // pérdida real menor que la teórica → se come más de lo que se anota
    if (realKg - theoKg > BAL_GAP_KG) verdict = 'underreport';
    else if (theoKg - realKg > BAL_GAP_KG) verdict = 'ahead';
    else verdict = 'consistent';
  }
  const ex = bars.map((b) => b.excess).filter((v): v is number => v !== null);
  const lo = Math.min(-300, ...ex);
  const hi = Math.max(300, ...ex);
  const step = lo < -1500 || hi > 1500 ? 500 : 250;
  return {
    from,
    bars,
    loggedDays: logged.length,
    unloggedDays: closed.length - logged.length,
    overDays: logged.filter((b) => (b.excess ?? 0) > 0).length,
    theoKg,
    realKg,
    verdict,
    yMin: Math.floor((lo * 1.1) / step) * step,
    yMax: Math.ceil((hi * 1.1) / step) * step,
  };
}

/** Días [from, to] inclusive. */
export function dayRange(from: DayKey, to: DayKey): DayKey[] {
  const out: DayKey[] = [];
  for (let d = from; d <= to; d = addDays(d, 1)) out.push(d);
  return out;
}
