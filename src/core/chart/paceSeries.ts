import type { RunRecord } from '@/core/run/record';
import { addDays, daysBetween, type DayKey } from '@/core/time/dates';

export type PaceRange = '90d' | 'all';

/** Carreras cortas distorsionan el ritmo (sprints, pruebas): mínimo 1 km. */
export const PACE_MIN_M = 1000;
/** Ventana de la media móvil (carreras). */
export const ROLL_N = 5;
/** Ritmos fuera de esto son errores de GPS o caminatas. */
const PACE_OK = (s: number) => s >= 150 && s <= 1200;

export interface PacePoint {
  /** día desde el inicio de la ventana */
  i: number;
  day: DayKey;
  paceS: number;
  km: number;
  id: string;
}

export interface PaceTrend {
  /** media de las últimas ROLL_N */
  recentS: number;
  /** media de las ROLL_N anteriores (null si no hay suficientes) */
  prevS: number | null;
  /** recent − prev: negativo = más rápido */
  deltaS: number | null;
}

export interface PaceSeries {
  from: DayKey;
  to: DayKey;
  span: number;
  points: PacePoint[];
  /** media móvil de ROLL_N carreras (desde la ROLL_N-ésima) */
  rolling: { i: number; paceS: number }[];
  best: PacePoint | null;
  trend: PaceTrend | null;
  /** dominio Y (s/km), min = más rápido */
  yMin: number;
  yMax: number;
}

const mean = (a: readonly number[]) => a.reduce((s, v) => s + v, 0) / a.length;

/** Valor del ritmo de una carrera (o null si no sirve para comparar). */
export function runPace(r: Pick<RunRecord, 'avgPaceS' | 'distanceM'>): number | null {
  if (r.distanceM < PACE_MIN_M || r.avgPaceS === null || !PACE_OK(r.avgPaceS)) return null;
  return r.avgPaceS;
}

export function paceSeries(runs: readonly RunRecord[], range: PaceRange, today: DayKey): PaceSeries {
  const valid = runs
    .map((r) => ({ r, p: runPace(r) }))
    .filter((x): x is { r: RunRecord; p: number } => x.p !== null)
    .sort((a, b) => (a.r.date === b.r.date ? a.r.startedAt - b.r.startedAt : a.r.date < b.r.date ? -1 : 1));
  const first = valid[0]?.r.date ?? today;
  // la ventana arranca en la primera carrera si el historial es más corto (no deja el gráfico vacío)
  const floor = first < today ? first : addDays(today, -6);
  const from = range === '90d' && addDays(today, -89) > floor ? addDays(today, -89) : floor;
  const inWin = valid.filter((x) => x.r.date >= from && x.r.date <= today);
  const points: PacePoint[] = inWin.map(({ r, p }) => ({ i: daysBetween(from, r.date), day: r.date, paceS: p, km: r.distanceM / 1000, id: r.id }));

  // media móvil sobre TODAS las válidas (no se reinicia en el borde de la ventana)
  const rollAll = valid.map((_, k) => (k + 1 >= ROLL_N ? mean(valid.slice(k + 1 - ROLL_N, k + 1).map((x) => x.p)) : null));
  const rolling = valid
    .map((x, k) => ({ day: x.r.date, v: rollAll[k] }))
    .filter((x): x is { day: DayKey; v: number } => x.v !== null && x.day >= from && x.day <= today)
    .map((x) => ({ i: daysBetween(from, x.day), paceS: x.v }));

  let best: PacePoint | null = null;
  for (const p of points) if (!best || p.paceS < best.paceS) best = p;

  const all = valid.map((x) => x.p);
  const trend: PaceTrend | null =
    all.length >= ROLL_N
      ? (() => {
          const recentS = mean(all.slice(-ROLL_N));
          const prev = all.length >= ROLL_N * 2 ? all.slice(-ROLL_N * 2, -ROLL_N) : null;
          const prevS = prev ? mean(prev) : null;
          return { recentS, prevS, deltaS: prevS === null ? null : recentS - prevS };
        })()
      : null;

  const ys = [...points.map((p) => p.paceS), ...rolling.map((p) => p.paceS)];
  const lo = ys.length ? Math.min(...ys) : 300;
  const hi = ys.length ? Math.max(...ys) : 420;
  const pad = Math.max(10, (hi - lo) * 0.12);
  // múltiplos de 15 s: las marcas caen en m:00, m:15, m:30, m:45
  const yMin = Math.floor((lo - pad) / 15) * 15;
  const yMax = Math.ceil((hi + pad) / 15) * 15;

  return { from, to: today, span: Math.max(1, daysBetween(from, today)), points, rolling, best, trend, yMin, yMax };
}

/** Marcas de ritmo en pasos de 15/30/60 s según el rango. */
export function paceTicks(yMin: number, yMax: number, n = 4): number[] {
  const span = yMax - yMin;
  const step = [15, 30, 60, 120].find((s) => span / s <= n) ?? 120;
  const out: number[] = [];
  for (let v = Math.ceil(yMin / step) * step; v <= yMax; v += step) out.push(v);
  return out;
}
