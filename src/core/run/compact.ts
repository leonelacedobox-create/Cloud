import { addDays, type DayKey } from '@/core/time/dates';
import { encode, simplify } from '@/core/gps/polyline';
import { decodeRoute, type RunRecord } from './record';

/** Rutas de más de 6 meses: se simplifican a 10 m (se ven igual en el mapa, ocupan ~55 % menos). */
export const COMPACT_AFTER_DAYS = 180;
export const COMPACT_TOL_M = 10;
const FACTORS = [1e5, 1e5, 1] as const;

/** Re-simplifica una ruta guardada tramo por tramo (las pausas siguen cortando la línea). */
export function compactRoute(route: readonly string[], tolM = COMPACT_TOL_M): string[] {
  const segs = new Map<number, ReturnType<typeof decodeRoute>>();
  for (const p of decodeRoute(route)) {
    const s = segs.get(p.s);
    if (s) s.push(p);
    else segs.set(p.s, [p]);
  }
  return [...segs.values()].map((seg) => encode(simplify(seg, tolM).map((p) => [p.lat, p.lon, Math.round(p.e / 1000)]), FACTORS));
}

const routeChars = (r: readonly string[]) => r.reduce((a, s) => a + s.length, 0);

/** Carreras que se compactarían: viejas, con ruta y todavía con la tolerancia original. */
export function compactable(runs: readonly RunRecord[], today: DayKey, afterDays = COMPACT_AFTER_DAYS): RunRecord[] {
  const cut = addDays(today, -afterDays);
  return runs.filter((r) => r.date < cut && r.route.length > 0 && (r.routeTolM ?? 0) < COMPACT_TOL_M);
}

/**
 * Compacta las rutas viejas. No toca distancia, tiempos, parciales ni récords: ya están calculados en el registro.
 * Marca `routeTolM` para no volver a procesarlas.
 */
export function compactRuns(runs: readonly RunRecord[], today: DayKey, afterDays = COMPACT_AFTER_DAYS) {
  const ids = new Set(compactable(runs, today, afterDays).map((r) => r.id));
  let saved = 0;
  const out = runs.map((r) => {
    if (!ids.has(r.id)) return r;
    const route = compactRoute(r.route);
    saved += routeChars(r.route) - routeChars(route);
    return { ...r, route, routeTolM: COMPACT_TOL_M };
  });
  return { runs: out, touched: ids.size, savedChars: saved };
}
