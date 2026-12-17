import { addDays, weekStart, type DayKey } from '@/core/time/dates';

export type WeekVerdict = 'advance' | 'stalled' | 'regress';

export interface WeekAvg {
  from: DayKey;
  to: DayKey;
  /** promedio de los pesajes de la semana, null si no hubo */
  avg: number | null;
  n: number;
}

export interface WeekCompare {
  current: WeekAvg;
  previous: WeekAvg;
  /** kg (actual − anterior), null si falta una de las dos */
  delta: number | null;
  verdict: WeekVerdict | null;
}

/** Por debajo de 200 g de diferencia entre promedios no hay avance que valga: estancado. */
export const STALL_KG = 0.2;

interface Point {
  date: DayKey;
  kg: number;
}

function avgOf(points: readonly Point[], from: DayKey, to: DayKey): WeekAvg {
  const xs = points.filter((p) => p.date >= from && p.date <= to);
  return { from, to, avg: xs.length ? Math.round((xs.reduce((s, p) => s + p.kg, 0) / xs.length) * 100) / 100 : null, n: xs.length };
}

export const weekVerdict = (delta: number): WeekVerdict => (delta <= -STALL_KG ? 'advance' : delta >= STALL_KG ? 'regress' : 'stalled');

/**
 * Comparador brutal: promedio de pesajes de esta semana (lunes → hoy) contra la semana pasada completa.
 * Promedios y no pesajes sueltos: el agua de un día no decide el veredicto.
 */
export function weekCompare(points: readonly Point[], today: DayKey): WeekCompare {
  const mon = weekStart(today);
  const current = avgOf(points, mon, today);
  const previous = avgOf(points, addDays(mon, -7), addDays(mon, -1));
  if (current.avg === null || previous.avg === null) return { current, previous, delta: null, verdict: null };
  const delta = Math.round((current.avg - previous.avg) * 100) / 100;
  return { current, previous, delta, verdict: weekVerdict(delta) };
}

export const VERDICT_TEXT: Record<WeekVerdict, { title: string; body: string }> = {
  advance: { title: 'Avance real', body: 'El promedio bajó. Esto es progreso, no suerte: repetilo.' },
  stalled: { title: 'Estancado', body: 'Misma semana que la anterior. El cuerpo se acomodó: apretá el déficit.' },
  regress: { title: 'Retroceso', body: 'El promedio subió. Perdiste una semana de trabajo. Corregí hoy.' },
};
