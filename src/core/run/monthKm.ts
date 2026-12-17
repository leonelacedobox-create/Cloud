import { kmTarget } from '@/core/challenges/challenges';
import { addDays, type DayKey } from '@/core/time/dates';

type RunLike = { date: DayKey; distanceM: number; kcal: number };

const ym = (k: DayKey) => k.slice(0, 7);
const dim = (y: number, m: number) => new Date(y, m, 0).getDate(); // m 1-12

export interface MonthKm {
  km: number;
  runs: number;
  kcal: number;
  /** km por día del mes (índice 0 = día 1) */
  daily: number[];
  day: number;
  daysInMonth: number;
  /** mes anterior hasta el mismo día (comparación justa) */
  prevToDate: number;
  prevTotal: number;
  /** al ritmo actual, cuántos km cierra el mes */
  projected: number;
  /** meta: la del desafío semanal llevada al mes */
  target: number;
  /** km por día que faltan para la meta (0 si ya está) */
  perDayNeeded: number;
}

/** Km del mes en curso contra el anterior y contra la meta. */
export function monthKm(runs: readonly RunLike[], today: DayKey): MonthKm {
  const [y, m, d] = today.split('-').map(Number) as [number, number, number];
  const days = dim(y, m);
  const cur = ym(today);
  const prevYm = m === 1 ? `${y - 1}-12` : `${y}-${String(m - 1).padStart(2, '0')}`;
  const prevDays = m === 1 ? dim(y - 1, 12) : dim(y, m - 1);
  const daily = Array.from({ length: days }, () => 0);
  let kcal = 0;
  let n = 0;
  let prevToDate = 0;
  let prevTotal = 0;
  for (const r of runs) {
    const km = r.distanceM / 1000;
    const rym = ym(r.date);
    if (rym === cur) {
      const di = Number(r.date.slice(8, 10)) - 1;
      if (di < d) {
        daily[di] = (daily[di] ?? 0) + km;
        kcal += r.kcal;
        n++;
      }
    } else if (rym === prevYm) {
      prevTotal += km;
      if (Number(r.date.slice(8, 10)) <= Math.min(d, prevDays)) prevToDate += km;
    }
  }
  const km = daily.reduce((s, v) => s + v, 0);
  // Meta: promedio semanal de las 4 semanas previas al mes, con el +15 % del desafío, llevado a los días del mes.
  const monthStart = `${cur}-01` as DayKey;
  const from = addDays(monthStart, -28);
  const last4 = runs.filter((r) => r.date >= from && r.date < monthStart).reduce((s, r) => s + r.distanceM / 1000, 0);
  const target = Math.round((kmTarget(last4 / 4) * days) / 7);
  const left = days - d + 1; // hoy cuenta
  return {
    km,
    runs: n,
    kcal,
    daily,
    day: d,
    daysInMonth: days,
    prevToDate,
    prevTotal,
    projected: (km / d) * days,
    target,
    perDayNeeded: Math.max(0, (target - km) / left),
  };
}
