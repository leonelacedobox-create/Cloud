import { timeAt } from './vsLast';

type Pt = { e: number; d: number };

/**
 * Perfil fino de ritmo: cada `stepM` metros, el ritmo de los últimos `windowM` (tiempo activo, interpolado). Sirve
 * de fondo al gráfico por km para ver dónde dentro del km aflojaste.
 */
export function paceProfile(points: readonly Pt[], stepM = 100, windowM = 200): { d: number; paceS: number }[] {
  const n = points.length;
  if (n < 2) return [];
  const total = points[n - 1]!.d;
  const out: { d: number; paceS: number }[] = [];
  for (let d = windowM; d <= total; d += stepM) {
    const t1 = timeAt(points, d);
    const t0 = timeAt(points, d - windowM);
    if (t1 === null || t0 === null || t1 <= t0) continue;
    out.push({ d, paceS: (t1 - t0) / 1000 / (windowM / 1000) });
  }
  return out;
}

export interface KmPaceRow {
  km: number;
  /** inicio y fin del tramo en m (el último puede ser parcial) */
  from: number;
  to: number;
  paceS: number;
  partial: boolean;
}

/** Ritmo de cada km (y del tramo final si tiene al menos 100 m). */
export function kmPaceRows(splitsMs: readonly number[], partial: { distM: number; durationMs: number } | null): KmPaceRow[] {
  const rows: KmPaceRow[] = splitsMs.map((ms, i) => ({ km: i + 1, from: i * 1000, to: (i + 1) * 1000, paceS: ms / 1000, partial: false }));
  if (partial && partial.distM >= 100 && partial.durationMs > 0) {
    const from = splitsMs.length * 1000;
    const paceS = partial.durationMs / 1000 / (partial.distM / 1000);
    // Un tramo final absurdo (tiempo parado al final, ruta guardada más corta) no se dibuja: aplastaría el eje.
    const worst = Math.max(0, ...rows.map((r) => r.paceS));
    if (!rows.length || paceS <= worst * 2) rows.push({ km: splitsMs.length + 1, from, to: from + partial.distM, paceS, partial: true });
  }
  return rows;
}

/**
 * Rango del eje (s/km) que muestra todos los km y el objetivo, con aire; el perfil fino se recorta a ese rango
 * para que un pico de GPS no aplaste el gráfico.
 */
export function paceDomain(rows: readonly KmPaceRow[], extra: (number | null)[] = []): [number, number] {
  const vals = [...rows.map((r) => r.paceS), ...extra.filter((v): v is number => v !== null)];
  const lo = Math.min(...vals);
  const hi = Math.max(...vals);
  const pad = Math.max(10, (hi - lo) * 0.25);
  return [Math.max(60, Math.floor((lo - pad) / 5) * 5), Math.ceil((hi + pad) / 5) * 5];
}
