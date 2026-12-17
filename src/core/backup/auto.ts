import { daysBetween, weekStart, type DayKey } from '@/core/time/dates';

/**
 * Copias automáticas en la bóveda: una por día (la primera apertura, o al cambiar el día con la app abierta).
 * Se guardan las de los últimos AUTO_KEEP días con copia y, además, la última de cada semana de las últimas
 * AUTO_WEEKS: un error que se nota tarde todavía tiene de dónde volver.
 */
export const AUTO_PREFIX = 'auto:';
export const AUTO_KEEP = 3;
export const AUTO_WEEKS = 4;

export const autoKey = (day: DayKey) => `${AUTO_PREFIX}${day}`;
export const autoDay = (key: string): DayKey => key.slice(AUTO_PREFIX.length);
export const isAutoKey = (key: string) => key.startsWith(AUTO_PREFIX);

/** Días que se conservan: los últimos `keep` y la más nueva de cada semana dentro de las últimas `weeks`. */
export function autoRetain(days: readonly DayKey[], today: DayKey, keep = AUTO_KEEP, weeks = AUTO_WEEKS): Set<DayKey> {
  const desc = [...new Set(days)].sort().reverse();
  const out = new Set(desc.slice(0, keep));
  const seen = new Set<DayKey>();
  for (const d of desc) {
    if (daysBetween(d, today) >= weeks * 7) break;
    const w = weekStart(d);
    if (seen.has(w)) continue;
    seen.add(w);
    out.add(d);
  }
  return out;
}

/** Semanal = se conserva solo por la regla de la semana (ya salió de los últimos días). */
export const isWeekly = (day: DayKey, days: readonly DayKey[], keep = AUTO_KEEP) => !new Set([...new Set(days)].sort().reverse().slice(0, keep)).has(day);

/**
 * Qué escribir y qué borrar hoy. Si ya hay copia de hoy, nada. Si el reloj volvió atrás
 * (hay copias de días posteriores), no se escribe una copia que se borraría enseguida.
 */
export function autoPlan(keys: readonly string[], today: DayKey, keep = AUTO_KEEP, weeks = AUTO_WEEKS): { write: string | null; remove: string[] } {
  const autos = keys.filter(isAutoKey);
  const k = autoKey(today);
  const days = [...autos.map(autoDay), today];
  const kept = autoRetain(days, today, keep, weeks);
  const write = autos.includes(k) || !kept.has(today) ? null : k;
  return { write, remove: autos.filter((x) => !kept.has(autoDay(x))).sort() };
}

/**
 * Copias de emergencia (una escritura falló por cuota): una por sesión de la app, se guardan las últimas 3.
 * Van aparte de las diarias: si después de recargar vuelve a fallar, la copia nueva no pisa la de la sesión anterior,
 * que es la única que tiene lo que no entró en disco.
 */
export const SOS_PREFIX = 'sos:';
export const SOS_KEEP = 3;
export const sosKey = (sessionIso: string) => `${SOS_PREFIX}${sessionIso}`;
export const isSosKey = (key: string) => key.startsWith(SOS_PREFIX);

/** Qué copias de emergencia sobran (las más viejas por encima de `keep`). */
export function sosRemove(keys: readonly string[], keep = SOS_KEEP): string[] {
  const s = keys.filter(isSosKey).sort();
  return s.slice(0, Math.max(0, s.length - keep));
}
