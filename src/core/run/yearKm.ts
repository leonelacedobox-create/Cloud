import type { DayKey } from '@/core/time/dates';

type RunLike = { date: DayKey; distanceM: number };

export interface YearKm {
  year: number;
  /** km por mes del año en curso (meses futuros en 0) */
  months: number[];
  /** km por mes del año anterior */
  prevMonths: number[];
  total: number;
  /** año anterior hasta el mismo día */
  prevToDate: number;
  prevTotal: number;
  /** a este ritmo, cómo cierra el año */
  projected: number;
  bestMonth: number | null;
  /** km por semana en lo que va del año */
  perWeek: number;
}

const doy = (y: number, m: number, d: number) => Math.round((Date.UTC(y, m - 1, d) - Date.UTC(y, 0, 1)) / 86_400_000) + 1;

export function yearKm(runs: readonly RunLike[], today: DayKey): YearKm {
  const [y, m, d] = today.split('-').map(Number) as [number, number, number];
  const months = Array.from({ length: 12 }, () => 0);
  const prevMonths = Array.from({ length: 12 }, () => 0);
  const todayDoy = doy(y, m, d);
  let prevToDate = 0;
  for (const r of runs) {
    const [ry, rm, rd] = r.date.split('-').map(Number) as [number, number, number];
    const km = r.distanceM / 1000;
    if (ry === y && r.date <= today) months[rm - 1]! += km;
    else if (ry === y - 1) {
      prevMonths[rm - 1]! += km;
      if (doy(ry, rm, rd) <= todayDoy) prevToDate += km;
    }
  }
  const total = months.reduce((s, v) => s + v, 0);
  const daysInYear = doy(y, 12, 31);
  let bestMonth: number | null = null;
  months.forEach((v, i) => {
    if (v > 0 && (bestMonth === null || v > months[bestMonth]!)) bestMonth = i;
  });
  return {
    year: y,
    months,
    prevMonths,
    total,
    prevToDate,
    prevTotal: prevMonths.reduce((s, v) => s + v, 0),
    projected: (total / todayDoy) * daysInYear,
    bestMonth,
    perWeek: total / (todayDoy / 7),
  };
}
