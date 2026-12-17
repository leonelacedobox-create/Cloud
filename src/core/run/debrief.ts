import type { RunRecord } from './record';

type RunLike = Pick<RunRecord, 'id' | 'startedAt' | 'distanceM' | 'durationMs' | 'kcal' | 'avgPaceS' | 'source' | 'intervals'>;

export interface Delta {
  /** valor de esta carrera menos la anterior */
  diff: number;
  /** true si la diferencia es una mejora (más km, más kcal, menos s/km) */
  better: boolean;
}

export interface Debrief {
  prev: { date: number; distance: Delta; pace: Delta | null; kcal: Delta } | null;
  /** puesto por distancia entre las carreras del mes (1 = la más larga) */
  monthRank: { pos: number; of: number };
  /** % de tus carreras (≥1 km) con peor ritmo promedio */
  paceBeatPct: number | null;
  /** gramos de grasa equivalentes */
  fatG: number;
}

const sameMonth = (a: number, b: number) => {
  const x = new Date(a);
  const y = new Date(b);
  return x.getFullYear() === y.getFullYear() && x.getMonth() === y.getMonth();
};

/** Informe de la carrera contra tu propio historial: la anterior, el mes y el ritmo. */
export function debrief(run: RunLike, history: readonly RunLike[]): Debrief {
  const others = history.filter((r) => r.id !== run.id);
  const before = others.filter((r) => r.startedAt < run.startedAt && !r.intervals).sort((a, b) => b.startedAt - a.startedAt);
  const p = before[0];
  const prev = p
    ? {
        date: p.startedAt,
        distance: { diff: run.distanceM - p.distanceM, better: run.distanceM >= p.distanceM },
        pace: run.avgPaceS !== null && p.avgPaceS !== null ? { diff: run.avgPaceS - p.avgPaceS, better: run.avgPaceS <= p.avgPaceS } : null,
        kcal: { diff: run.kcal - p.kcal, better: run.kcal >= p.kcal },
      }
    : null;
  const month = [...others.filter((r) => sameMonth(r.startedAt, run.startedAt)), run];
  const pos = 1 + month.filter((r) => r !== run && r.distanceM > run.distanceM).length;
  const paced = others.filter((r) => r.distanceM >= 1000 && r.avgPaceS !== null);
  const paceBeatPct =
    run.avgPaceS !== null && run.distanceM >= 1000 && paced.length >= 3 ? Math.round((paced.filter((r) => r.avgPaceS! > run.avgPaceS!).length / paced.length) * 100) : null;
  return { prev, monthRank: { pos, of: month.length }, paceBeatPct, fatG: Math.round(run.kcal / 7.7) };
}
