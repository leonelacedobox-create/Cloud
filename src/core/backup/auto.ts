import type { DayKey } from '@/core/time/dates';

/** Copias automáticas en la bóveda: una por día (la primera apertura), se guardan las últimas N. */
export const AUTO_PREFIX = 'auto:';
export const AUTO_KEEP = 3;

export const autoKey = (day: DayKey) => `${AUTO_PREFIX}${day}`;
export const autoDay = (key: string): DayKey => key.slice(AUTO_PREFIX.length);
export const isAutoKey = (key: string) => key.startsWith(AUTO_PREFIX);

/**
 * Qué escribir y qué borrar hoy. Si ya hay copia de hoy, nada. Si el reloj volvió atrás
 * (hay copias de días posteriores), no se escribe una copia que se borraría enseguida.
 */
export function autoPlan(keys: readonly string[], today: DayKey, keep = AUTO_KEEP): { write: string | null; remove: string[] } {
  const autos = keys.filter(isAutoKey).sort();
  const k = autoKey(today);
  const all = autos.includes(k) ? autos : [...autos, k].sort();
  const remove = all.slice(0, Math.max(0, all.length - keep));
  const write = autos.includes(k) || remove.includes(k) ? null : k;
  return { write, remove: remove.filter((x) => x !== k) };
}
