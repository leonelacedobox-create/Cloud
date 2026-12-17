import type { RunRecord } from '@/core/run/record';
import { addDays, type DayKey } from '@/core/time/dates';
import { SLEEP_GOAL_H } from './sleep';

/**
 * Sueño contra rendimiento: el ritmo de cada carrera se compara con TU ritmo medio de los 28 días previos
 * (así la mejora de forma no se confunde con el sueño) y se agrupa por cuánto dormiste la noche anterior.
 */
export const PERF_WINDOW_DAYS = 90;
export const BASE_DAYS = 28;
export const PACE_MIN_M = 2000;
export const MIN_PAIRS = 5;

export type Bucket = 'short' | 'mid' | 'good';
export const BUCKETS: readonly Bucket[] = ['short', 'mid', 'good'];
export const BUCKET_LABEL: Record<Bucket, string> = { short: '< 6 h', mid: '6–7 h', good: `≥ ${SLEEP_GOAL_H} h` };
export const bucketOf = (h: number): Bucket => (h < 6 ? 'short' : h < SLEEP_GOAL_H ? 'mid' : 'good');

export interface Pair {
  day: DayKey;
  h: number;
  /** segundos por km más rápido que tu media (negativo = más lento) */
  gainS: number;
}

export interface BucketStat {
  b: Bucket;
  /** noches con sueño cargado */
  nights: number;
  /** de esas, cuántas terminaron en día entrenado */
  trained: number;
  /** carreras comparables */
  runs: number;
  /** ganancia media en s/km (null sin carreras) */
  gainS: number | null;
}

export interface SleepPerf {
  pairs: Pair[];
  buckets: BucketStat[];
  /** correlación de Pearson horas ↔ ganancia (null con menos de MIN_PAIRS) */
  r: number | null;
  /** s/km de diferencia entre dormir bien y dormir poco (null si falta algún grupo) */
  edgeS: number | null;
  /** días entrenados: % con sueño bueno menos % con sueño corto (puntos) */
  edgeTrainPts: number | null;
}

const longRun = (r: RunRecord) => r.distanceM >= PACE_MIN_M && r.durationMs > 0;
const paceOf = (rs: readonly RunRecord[]) => {
  const ms = rs.reduce((a, r) => a + (r.movingMs ?? r.durationMs), 0);
  const km = rs.reduce((a, r) => a + r.distanceM, 0) / 1000;
  return ms / 1000 / km;
};

export function pearson(xs: readonly number[], ys: readonly number[]): number | null {
  const n = xs.length;
  if (n < 2 || ys.length !== n) return null;
  const mx = xs.reduce((a, b) => a + b, 0) / n;
  const my = ys.reduce((a, b) => a + b, 0) / n;
  let sxy = 0;
  let sxx = 0;
  let syy = 0;
  for (let i = 0; i < n; i++) {
    const dx = xs[i]! - mx;
    const dy = ys[i]! - my;
    sxy += dx * dy;
    sxx += dx * dx;
    syy += dy * dy;
  }
  if (sxx === 0 || syy === 0) return null;
  return Math.round((sxy / Math.sqrt(sxx * syy)) * 100) / 100;
}

export function sleepPerf(o: {
  runs: readonly RunRecord[];
  sleepOn: (day: DayKey) => number | null;
  trainedOn: (day: DayKey) => boolean;
  today: DayKey;
}): SleepPerf {
  const from = addDays(o.today, -(PERF_WINDOW_DAYS - 1));
  const long = o.runs.filter(longRun);
  const byDay = new Map<DayKey, RunRecord[]>();
  for (const r of long) if (r.date >= from && r.date <= o.today) byDay.set(r.date, [...(byDay.get(r.date) ?? []), r]);
  const pairs: Pair[] = [];
  for (const [day, rs] of byDay) {
    const h = o.sleepOn(day);
    if (h === null) continue;
    const lo = addDays(day, -BASE_DAYS); // fuera del filtro: era una cuenta de fechas por carrera y por día
    const base = long.filter((r) => r.date < day && r.date >= lo);
    if (base.length < 2) continue;
    pairs.push({ day, h, gainS: Math.round(paceOf(base) - paceOf(rs)) });
  }
  pairs.sort((a, b) => a.day.localeCompare(b.day));
  const buckets: BucketStat[] = BUCKETS.map((b) => ({ b, nights: 0, trained: 0, runs: 0, gainS: null }));
  const get = (b: Bucket) => buckets.find((x) => x.b === b)!;
  // hoy no entra a la tasa de días entrenados: el día no terminó
  for (let i = 1; i <= PERF_WINDOW_DAYS; i++) {
    const day = addDays(o.today, -i);
    const h = o.sleepOn(day);
    if (h === null) continue;
    const s = get(bucketOf(h));
    s.nights++;
    if (o.trainedOn(day)) s.trained++;
  }
  for (const b of BUCKETS) {
    const ps = pairs.filter((p) => bucketOf(p.h) === b);
    const s = get(b);
    s.runs = ps.length;
    s.gainS = ps.length ? Math.round(ps.reduce((a, p) => a + p.gainS, 0) / ps.length) : null;
  }
  const r = pairs.length >= MIN_PAIRS ? pearson(pairs.map((p) => p.h), pairs.map((p) => p.gainS)) : null;
  const good = get('good');
  const low = get('short').runs ? get('short') : get('mid');
  const edgeS = good.gainS !== null && low.gainS !== null && low.b !== 'good' ? good.gainS - low.gainS : null;
  const lowN = get('short').nights ? get('short') : get('mid');
  const rate = (s: BucketStat) => (s.nights ? (s.trained / s.nights) * 100 : null);
  const gr = rate(good);
  const lr = rate(lowN);
  const edgeTrainPts = gr !== null && lr !== null && good.nights >= 3 && lowN.nights >= 3 ? Math.round(gr - lr) : null;
  return { pairs, buckets, r, edgeS, edgeTrainPts };
}

export function strengthOf(r: number): string {
  const a = Math.abs(r);
  return a < 0.1 ? 'nula' : a < 0.3 ? 'débil' : a < 0.5 ? 'moderada' : 'fuerte';
}

/** Conclusión en una línea, sin vueltas. */
export function sleepVerdict(p: SleepPerf): string {
  if (p.pairs.length < MIN_PAIRS) return `Faltan datos: ${p.pairs.length}/${MIN_PAIRS} carreras de 2 km o más con el sueño de la noche anterior cargado.`;
  if (p.edgeS !== null && p.edgeS >= 5) return `Durmiendo ${SLEEP_GOAL_H} h o más corrés ${p.edgeS} s/km más rápido. El sueño es entrenamiento.`;
  if (p.edgeS !== null && p.edgeS <= -5) return `Con poco sueño corrés ${-p.edgeS} s/km más rápido: raro. Seguí cargando para confirmarlo.`;
  if (p.edgeTrainPts !== null && p.edgeTrainPts >= 15) return `Durmiendo bien entrenás ${p.edgeTrainPts} puntos más de los días. El sueño sostiene la constancia.`;
  return 'Por ahora el sueño no mueve tu ritmo de forma clara. Seguí cargando noches.';
}
