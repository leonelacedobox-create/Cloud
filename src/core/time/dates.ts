/** Utilidades de fecha en hora LOCAL. Un "día" se identifica como 'YYYY-MM-DD'. */
export type DayKey = string;

const p2 = (n: number) => String(n).padStart(2, '0');

export const MS_DAY = 86_400_000;

export function dayKey(d: Date = new Date()): DayKey {
  return `${d.getFullYear()}-${p2(d.getMonth() + 1)}-${p2(d.getDate())}`;
}

const validKeys = new Set<string>();
export function isDayKey(v: unknown): v is DayKey {
  if (typeof v !== 'string') return false;
  if (validKeys.has(v)) return true;
  if (!/^\d{4}-\d{2}-\d{2}$/.test(v)) return false;
  const ok = dayKey(parseDayKey(v)) === v;
  if (ok) {
    if (validKeys.size >= CACHE_MAX) validKeys.clear();
    validKeys.add(v);
  }
  return ok;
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

/**
 * Aritmética de calendario en UTC: sumar días o contar días entre fechas no depende
 * de la zona horaria, y en UTC no hay cambios de horario. Evita crear Date locales
 * en los bucles calientes (libro de días, racha, deuda, calendario).
 */
/** Memorias acotadas: los mismos pocos miles de días se convierten una y otra vez en los bucles del HUD. */
const CACHE_MAX = 20_000;
const numOf = new Map<string, number>();
const keyOf = new Map<number, DayKey>();
function dayNum(k: DayKey): number {
  let n = numOf.get(k);
  if (n === undefined) {
    n = Date.UTC(+k.slice(0, 4), +k.slice(5, 7) - 1, +k.slice(8, 10)) / MS_DAY;
    if (numOf.size >= CACHE_MAX) numOf.clear();
    numOf.set(k, n);
  }
  return n;
}
function fromDayNum(n: number): DayKey {
  let k = keyOf.get(n);
  if (k === undefined) {
    const d = new Date(n * MS_DAY);
    k = `${d.getUTCFullYear()}-${p2(d.getUTCMonth() + 1)}-${p2(d.getUTCDate())}`;
    if (keyOf.size >= CACHE_MAX) keyOf.clear();
    keyOf.set(n, k);
  }
  return k;
}

export function addDays(k: DayKey, n: number): DayKey {
  return fromDayNum(dayNum(k) + n);
}

/** Días calendario de a → b (b - a). */
export function daysBetween(a: DayKey, b: DayKey): number {
  return dayNum(b) - dayNum(a);
}

export function fmtDay(k: DayKey): string {
  const [y, m, d] = k.split('-');
  return `${d}/${m}/${y}`;
}

/** Lunes (día de inicio) de la semana del día dado. */
export function weekStart(k: DayKey): DayKey {
  const n = dayNum(k);
  const dow = (new Date(n * MS_DAY).getUTCDay() + 6) % 7; // lunes = 0
  return fromDayNum(n - dow);
}
