/** Utilidades de fecha en hora LOCAL. Un "día" se identifica como 'YYYY-MM-DD'. */
export type DayKey = string;

const p2 = (n: number) => String(n).padStart(2, '0');

export const MS_DAY = 86_400_000;

export function dayKey(d: Date = new Date()): DayKey {
  return `${d.getFullYear()}-${p2(d.getMonth() + 1)}-${p2(d.getDate())}`;
}

export function isDayKey(v: unknown): v is DayKey {
  if (typeof v !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(v)) return false;
  const d = parseDayKey(v);
  return dayKey(d) === v;
}

/** Medianoche local del día. */
export function parseDayKey(k: DayKey): Date {
  const [y, m, d] = k.split('-').map(Number) as [number, number, number];
  return new Date(y, m - 1, d);
}

/** Último milisegundo local del día. */
export function endOfDay(k: DayKey): Date {
  const d = parseDayKey(k);
  d.setHours(23, 59, 59, 999);
  return d;
}

export function addDays(k: DayKey, n: number): DayKey {
  const d = parseDayKey(k);
  d.setDate(d.getDate() + n);
  return dayKey(d);
}

/** Días calendario de a → b (b - a). Seguro frente a cambios de horario. */
export function daysBetween(a: DayKey, b: DayKey): number {
  return Math.round((parseDayKey(b).getTime() - parseDayKey(a).getTime()) / MS_DAY);
}

export function fmtDay(k: DayKey): string {
  const [y, m, d] = k.split('-');
  return `${d}/${m}/${y}`;
}

/** Lunes (día de inicio) de la semana del día dado. */
export function weekStart(k: DayKey): DayKey {
  const d = parseDayKey(k);
  const dow = (d.getDay() + 6) % 7; // lunes = 0
  return addDays(k, -dow);
}
