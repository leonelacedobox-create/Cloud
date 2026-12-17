import { isTestKind, type TestKind } from '@/core/training/fitnessTest';
import { haversine } from '@/core/gps/geo';
import { isLaps, type Lap } from './laps';
import { parseTags, type RunTag } from './tags';
import { checkRoute, type RouteIssue } from './routeCheck';
import { decode, encode, simplify } from '@/core/gps/polyline';
import { dayKey, isDayKey, type DayKey } from '@/core/time/dates';
import type { RunState, TrackPoint } from './engine';
import { isGoal, type Goal } from './goal';
import { isIntervalCfg, type IntervalCfg } from './intervals';
import { computeSplits } from './splits';
import { summarize } from './summary';

/** Carrera guardada. La ruta va simplificada y codificada (lat, lon, segundos activos). */
export interface RunRecord {
  id: string;
  date: DayKey;
  startedAt: number;
  endedAt: number;
  durationMs: number;
  distanceM: number;
  kcal: number;
  avgPaceS: number | null;
  maxSpeedMs: number;
  splitsMs: number[]; // duración de cada km completo
  best1kMs: number | null;
  best5kMs: number | null;
  route: string[]; // un string por tramo
  source: 'gps' | 'manual';
  kg: number; // peso al correr
  goal: Goal | null;
  targetPaceS: number | null;
  intervals: IntervalCfg | null;
  note?: string;
  /** tolerancia (m) con la que se simplificó la ruta si se compactó; sin valor = la original (3 m) */
  routeTolM?: number;
  /** tiempo en movimiento (ms): activo menos el tiempo parado sin pausar */
  movingMs?: number;
  /** desnivel positivo / negativo (m), si el GPS dio altitud */
  elevGainM?: number;
  elevLossM?: number;
  /** vueltas marcadas a mano (tiempo activo y distancia acumulados) */
  laps?: Lap[];
  /** terreno y clima */
  tags?: RunTag[];
  /** carrera hecha como prueba de esfuerzo */
  test?: TestKind;
  /** revisada a mano: el filtro de rutas sospechosas no la vuelve a marcar */
  reviewed?: boolean;
}

const FACTORS = [1e5, 1e5, 1] as const;
/** Tolerancia de simplificación: 3 m no se ven en un mapa y ahorran ~80% de puntos. */
export const ROUTE_TOLERANCE_M = 3;

/** Mejor tiempo (ms activos) para cubrir `distM` dentro de la ruta (ventana deslizante, interpolada). */
export function bestEffortMs(points: readonly TrackPoint[], distM: number): number | null {
  const n = points.length;
  if (n < 2 || points[n - 1]!.d < distM) return null;
  let best = Infinity;
  let j = 0;
  for (let i = 0; i < n; i++) {
    const start = points[i]!;
    const goal = start.d + distM;
    if (j < i) j = i;
    while (j < n && points[j]!.d < goal) j++;
    if (j >= n) break;
    const a = points[j - 1]!;
    const b = points[j]!;
    const f = b.d > a.d ? (goal - a.d) / (b.d - a.d) : 1;
    const eAt = a.e + f * (b.e - a.e);
    best = Math.min(best, eAt - start.e);
  }
  return Number.isFinite(best) ? best : null;
}

export function encodeRoute(points: readonly TrackPoint[]): string[] {
  const bySeg = new Map<number, TrackPoint[]>();
  for (const p of points) {
    const arr = bySeg.get(p.s);
    if (arr) arr.push(p);
    else bySeg.set(p.s, [p]);
  }
  return [...bySeg.values()].map((seg) => encode(simplify(seg, ROUTE_TOLERANCE_M).map((p) => [p.lat, p.lon, Math.round(p.e / 1000)]), FACTORS));
}

/** Reconstruye puntos (distancia recalculada) para dibujar y analizar. */
export function decodeRoute(route: readonly string[]): TrackPoint[] {
  const out: TrackPoint[] = [];
  let d = 0;
  route.forEach((str, s) => {
    let prev: TrackPoint | null = null;
    for (const [lat, lon, e] of decode(str, FACTORS)) {
      if (prev) d += haversine(prev, { lat: lat!, lon: lon! });
      const p: TrackPoint = { lat: lat!, lon: lon!, t: 0, e: e! * 1000, d, s };
      out.push(p);
      prev = p;
    }
  });
  return out;
}

export function buildRecord(s: RunState, kg: number, id: string): RunRecord {
  const sum = summarize(s, kg);
  return {
    id,
    date: dayKey(new Date(sum.startedAt)),
    startedAt: sum.startedAt,
    endedAt: sum.endedAt,
    durationMs: sum.durationMs,
    distanceM: sum.distanceM,
    kcal: sum.kcal,
    avgPaceS: sum.avgPaceS,
    maxSpeedMs: sum.maxSpeedMs,
    splitsMs: computeSplits(s.points).map((x) => Math.round(x.durationMs)),
    best1kMs: bestEffortMs(s.points, 1000),
    best5kMs: bestEffortMs(s.points, 5000),
    route: encodeRoute(s.points),
    source: 'gps',
    kg,
    goal: s.goal,
    targetPaceS: s.targetPaceS,
    intervals: s.intervals,
    ...(s.laps.length ? { laps: s.laps } : {}),
    ...(s.test ? { test: s.test } : {}),
    ...(sum.movingMs !== null ? { movingMs: Math.round(sum.movingMs) } : {}),
    ...(sum.elevGainM !== null ? { elevGainM: sum.elevGainM, elevLossM: sum.elevLossM ?? 0 } : {}),
  };
}

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
const numOrNull = (v: unknown) => (num(v) ? v : null);

export function parseRecord(v: unknown): RunRecord | null {
  const r = v as Record<string, unknown> | null;
  if (!r || typeof r.id !== 'string' || !isDayKey(r.date)) return null;
  if (!num(r.startedAt) || !num(r.durationMs) || !num(r.distanceM) || !num(r.kcal)) return null;
  const out: RunRecord = {
    id: r.id,
    date: r.date,
    startedAt: r.startedAt,
    endedAt: num(r.endedAt) ? r.endedAt : r.startedAt + r.durationMs,
    durationMs: r.durationMs,
    distanceM: r.distanceM,
    kcal: r.kcal,
    avgPaceS: numOrNull(r.avgPaceS),
    maxSpeedMs: num(r.maxSpeedMs) ? r.maxSpeedMs : 0,
    splitsMs: Array.isArray(r.splitsMs) ? r.splitsMs.filter(num) : [],
    best1kMs: numOrNull(r.best1kMs),
    best5kMs: numOrNull(r.best5kMs),
    route: Array.isArray(r.route) ? r.route.filter((x): x is string => typeof x === 'string') : [],
    source: r.source === 'manual' ? 'manual' : 'gps',
    kg: num(r.kg) ? r.kg : 0,
    goal: isGoal(r.goal) ? r.goal : null,
    targetPaceS: numOrNull(r.targetPaceS),
    intervals: isIntervalCfg(r.intervals) ? r.intervals : null,
  };
  if (typeof r.note === 'string') out.note = r.note;
  if (num(r.routeTolM)) out.routeTolM = r.routeTolM;
  if (num(r.movingMs) && r.movingMs >= 0) out.movingMs = r.movingMs;
  if (isLaps(r.laps) && r.laps.length) out.laps = r.laps;
  if (r.reviewed === true) out.reviewed = true;
  if (isTestKind(r.test)) out.test = r.test;
  const tags = parseTags(r.tags);
  if (tags.length) out.tags = tags;
  if (num(r.elevGainM) && r.elevGainM >= 0) out.elevGainM = r.elevGainM;
  if (num(r.elevLossM) && r.elevLossM >= 0) out.elevLossM = r.elevLossM;
  return out;
}

/** Resumen para la UI a partir de un registro guardado. */
export function recordSummary(r: RunRecord) {
  return {
    startedAt: r.startedAt,
    endedAt: r.endedAt,
    durationMs: r.durationMs,
    distanceM: r.distanceM,
    avgPaceS: r.avgPaceS,
    maxSpeedMs: r.maxSpeedMs,
    kcal: r.kcal,
    pauses: Math.max(0, r.route.length - 1),
    movingMs: r.movingMs ?? null,
    elevGainM: r.elevGainM ?? null,
    elevLossM: r.elevLossM ?? null,
  };
}

/** Parciales con tiempo acumulado, desde las duraciones guardadas. */
export function recordSplits(r: RunRecord) {
  let at = 0;
  return r.splitsMs.map((durationMs, i) => {
    at += durationMs;
    return { km: i + 1, atMs: at, durationMs };
  });
}

/**
 * Problemas de una carrera guardada: sólo corta y vehículo. La ruta guardada está simplificada (en una recta quedan
 * pocos puntos), así que los huecos no se pueden medir; la calidad de GPS no se guarda.
 */
export function recordIssues(r: RunRecord): RouteIssue[] {
  if (r.reviewed || r.source !== 'gps') return [];
  return checkRoute({ distanceM: r.distanceM, activeMs: r.durationMs, maxSpeedMs: r.maxSpeedMs, gapMs: 0, quality: null, intervals: !!r.intervals });
}
