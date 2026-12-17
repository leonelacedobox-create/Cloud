import type { DayKey } from './dates';

const cache = new WeakMap<readonly object[], Map<DayKey, unknown[]>>();
const EMPTY: readonly never[] = [];

/**
 * Índice por fecha, memoizado por referencia de la lista (los stores devuelven
 * la misma referencia hasta que cambian). Convierte O(n) por día en O(1).
 */
export function onDate<T extends { date: DayKey }>(list: readonly T[], day: DayKey): readonly T[] {
  let idx = cache.get(list) as Map<DayKey, T[]> | undefined;
  if (!idx) {
    idx = new Map();
    for (const it of list) {
      const arr = idx.get(it.date);
      if (arr) arr.push(it);
      else idx.set(it.date, [it]);
    }
    cache.set(list, idx as Map<DayKey, unknown[]>);
  }
  return idx.get(day) ?? EMPTY;
}

/** Último elemento con fecha ≤ day en una lista ORDENADA por fecha (búsqueda binaria). */
export function lastOnOrBefore<T extends { date: DayKey }>(sorted: readonly T[], day: DayKey): T | undefined {
  let lo = 0;
  let hi = sorted.length - 1;
  let ans = -1;
  while (lo <= hi) {
    const mid = (lo + hi) >> 1;
    if (sorted[mid]!.date <= day) {
      ans = mid;
      lo = mid + 1;
    } else hi = mid - 1;
  }
  return ans < 0 ? undefined : sorted[ans];
}
