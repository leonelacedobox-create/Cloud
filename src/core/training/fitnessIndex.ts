import type { RunRecord } from '@/core/run/record';
import { EXERCISES, type Exercise, type StrengthSet } from '@/core/strength/strength';
import { addDays, daysBetween, type DayKey } from '@/core/time/dates';
import { testHistory } from './fitnessTest';
import { dec, int } from '@/core/format/number';

/**
 * Índice de mejora física: cada métrica del último mes contra la misma métrica del PRIMER mes registrado.
 * 100 = igual que al empezar; 115 = 15 % mejor en promedio. Cada métrica se topa en ±50 % para que una
 * sola no tape al resto.
 */
export const WINDOW_DAYS = 28;
export const CLAMP_PCT = 50;
/** carreras que entran al ritmo medio: las de 2 km o más */
export const PACE_MIN_M = 2000;

export type MetricId = 'pace' | 'best1k' | 'volume' | 'vo2' | Exercise;

export interface Metric {
  id: MetricId;
  label: string;
  first: number;
  now: number;
  /** true si menos es mejor (ritmo, tiempo) */
  lower: boolean;
  /** mejora en %, positiva = mejor, topada en ±50 */
  pct: number;
}

export interface FitnessIndex {
  /** primer día con registros */
  start: DayKey;
  /** último día del primer mes */
  firstEnd: DayKey;
  /** primer día de la ventana actual */
  nowFrom: DayKey;
  /** true cuando la ventana actual ya no se pisa con el primer mes */
  ready: boolean;
  /** días que faltan para poder comparar */
  waitDays: number;
  metrics: Metric[];
  /** métricas del primer mes (base) aunque todavía no se pueda comparar */
  base: { id: MetricId; label: string; value: number; lower: boolean }[];
  index: number | null;
}

const LABEL: Record<MetricId, string> = {
  pace: 'Ritmo medio',
  best1k: 'Mejor km',
  volume: 'Km/semana',
  vo2: 'VO₂máx (prueba)',
  pushups: EXERCISES.pushups.label,
  situps: EXERCISES.situps.label,
  squats: EXERCISES.squats.label,
  plank: EXERCISES.plank.label,
};

const inWin = (d: DayKey, from: DayKey, to: DayKey) => d >= from && d <= to;

function windowValues(runs: readonly RunRecord[], sets: readonly StrengthSet[], from: DayKey, to: DayKey) {
  const rs = runs.filter((r) => inWin(r.date, from, to));
  const long = rs.filter((r) => r.distanceM >= PACE_MIN_M && r.durationMs > 0);
  const v = new Map<MetricId, number>();
  if (long.length >= 2) {
    const ms = long.reduce((a, r) => a + (r.movingMs ?? r.durationMs), 0);
    const km = long.reduce((a, r) => a + r.distanceM, 0) / 1000;
    v.set('pace', ms / 1000 / km);
  }
  const b1 = rs.map((r) => r.best1kMs).filter((x): x is number => x !== null && x >= 140_000);
  if (b1.length) v.set('best1k', Math.min(...b1) / 1000);
  if (rs.length) v.set('volume', rs.reduce((a, r) => a + r.distanceM, 0) / 1000 / (WINDOW_DAYS / 7));
  for (const s of sets) if (inWin(s.date, from, to) && s.amount > (v.get(s.ex) ?? 0)) v.set(s.ex, s.amount);
  return v;
}

const LOWER: ReadonlySet<MetricId> = new Set(['pace', 'best1k']);
const ORDER: MetricId[] = ['vo2', 'pace', 'best1k', 'volume', 'pushups', 'squats', 'situps', 'plank'];

const clampPct = (x: number) => Math.max(-CLAMP_PCT, Math.min(CLAMP_PCT, x));

export function improvement(first: number, now: number, lower: boolean): number {
  if (first <= 0) return 0;
  return Math.round(clampPct(((lower ? first - now : now - first) / first) * 100) * 10) / 10;
}

export function fitnessIndex(runs: readonly RunRecord[], sets: readonly StrengthSet[], today: DayKey): FitnessIndex | null {
  let start: DayKey | null = null;
  for (const r of runs) if (r.date <= today && (!start || r.date < start)) start = r.date;
  for (const s of sets) if (s.date <= today && (!start || s.date < start)) start = s.date;
  if (!start) return null;
  const firstEnd = addDays(start, WINDOW_DAYS - 1);
  const nowFrom = addDays(today, -(WINDOW_DAYS - 1));
  const ready = nowFrom > firstEnd;
  const waitDays = ready ? 0 : daysBetween(today, addDays(firstEnd, WINDOW_DAYS));
  const a = windowValues(runs, sets, start, firstEnd);
  const b = ready ? windowValues(runs, sets, nowFrom, today) : new Map<MetricId, number>();
  // VO₂: primera prueba contra la última (si hay dos y la primera cayó en el primer mes o después)
  const tests = testHistory(runs).filter((t) => t.date <= today);
  if (tests.length) a.set('vo2', tests[0]!.vo2);
  if (tests.length >= 2 && ready) b.set('vo2', tests.at(-1)!.vo2);
  const base = ORDER.filter((id) => a.has(id)).map((id) => ({ id, label: LABEL[id], value: a.get(id)!, lower: LOWER.has(id) }));
  const metrics: Metric[] = [];
  for (const id of ORDER) {
    const f = a.get(id);
    const n = b.get(id);
    if (f === undefined || n === undefined) continue;
    const lower = LOWER.has(id);
    metrics.push({ id, label: LABEL[id], first: f, now: n, lower, pct: improvement(f, n, lower) });
  }
  const index = metrics.length ? Math.round(100 + metrics.reduce((s, m) => s + m.pct, 0) / metrics.length) : null;
  return { start, firstEnd, nowFrom, ready, waitDays, metrics, base, index };
}

/** Valor de una métrica en texto: ritmo y km en min:ss, volumen en km, fuerza en reps o segundos. */
export function fmtMetric(id: MetricId, v: number): string {
  if (id === 'pace' || id === 'best1k') {
    const s = Math.round(v);
    return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  }
  if (id === 'volume') return dec(v);
  if (id === 'vo2') return dec(v, 0);
  if (id === 'plank') return `${Math.round(v)} s`;
  return `${int(v)}`;
}

export type IndexLevel = 'down' | 'flat' | 'up' | 'strong';
export const indexLevel = (i: number): IndexLevel => (i < 98 ? 'down' : i < 103 ? 'flat' : i < 115 ? 'up' : 'strong');
export const LEVEL_TEXT: Record<IndexLevel, string> = {
  down: 'Peor que al empezar. Algo se rompió: carga, sueño o constancia.',
  flat: 'Igual que el primer mes. Estancado: subí la exigencia.',
  up: 'Mejor que al empezar. Seguí apretando.',
  strong: 'Mucho mejor que al empezar. Esto es lo que da la constancia.',
};
