import type { DayKey } from '@/core/time/dates';
import { isObj } from './config';
import { CHECKPOINTS, type EvacConfig } from './config';
import { leftM, parseTrace, progressM, type EvacLive, type EvacSample } from './engine';

/**
 * Resultados de las evacuaciones con GPS (C2 0.0.104): cómo terminó cada una, cuánto se corrió de verdad y la deuda
 * que dejó. Viven en `dos:evac` (campo `log`, nuevo y opcional: el formato sigue en `v1`). La carrera en sí está en
 * el historial de siempre; acá solo se anota su `runId`.
 */

export type EvacOutcome = 'EXTRACTED' | 'CAUGHT' | 'ABORTED';
const OUTCOMES: readonly EvacOutcome[] = ['EXTRACTED', 'CAUGHT', 'ABORTED'];

/** Extras con que se jugó (C2 0.0.105): oleadas, sin radar, carga pesada, extracción caliente, puntos de control. */
export type EvacMod = 'surge' | 'radar' | 'load' | 'hot' | 'cp';
const MODS: readonly EvacMod[] = ['surge', 'radar', 'load', 'hot', 'cp'];

export interface EvacResult {
  /** fin de la evacuación (ms); identifica el resultado */
  at: number;
  /** día local del fin: ahí cae la deuda */
  day: DayKey;
  /** carrera guardada en el historial (null: no se guardó, o todavía no) */
  runId: string | null;
  outcome: EvacOutcome;
  /** km reales desde el «ya» */
  km: number;
  /** distancia al helicóptero configurada */
  goalKm: number;
  hordeKmh: number;
  leadM: number;
  /** ventaja al final (m, 0 si te alcanzó) */
  gapM: number;
  /** del «ya» al final */
  fleeMs: number;
  /** km de deuda anotados (0: ninguno) */
  debtKm: number;
  // ── C2 0.0.105 (un resultado anterior los toma vacíos) ──
  mods: EvacMod[];
  /** puntos de control alcanzados */
  cps: number;
  /** frenesíes que se desataron */
  frenzies: number;
  /** lo más cerca que llegó la horda (m; null: resultado anterior al dato) */
  minGapM: number | null;
  /** muestras para el post-mortem (solo las de los resultados más nuevos; vacío en los demás) */
  trace: EvacSample[];
}

/** Tope del registro: los más viejos se descartan (cada uno ocupa ~250 bytes sin muestras). */
export const MAX_LOG = 300;
/** Cuántos resultados, los más nuevos, guardan sus muestras (cada uno, hasta ~6 KB). */
export const TRACE_KEEP = 20;

/** Deuda de una baja en combate: lo que faltaba hasta el helicóptero, redondeado hacia arriba a 0,1 km. */
export const debtFor = (l: EvacLive): number => (l.phase === 'CAUGHT' && l.cfg.debtOnCaught ? Math.max(0.1, Math.ceil(leftM(l) / 100) / 10) : 0);

export function resultOf(l: EvacLive, day: DayKey, runId: string | null = null): EvacResult {
  const outcome: EvacOutcome = l.phase === 'EXTRACTED' || l.phase === 'CAUGHT' ? l.phase : 'ABORTED';
  const at = l.endedAt ?? l.lastT;
  return {
    at,
    day,
    runId,
    outcome,
    km: Math.round(progressM(l)) / 1000,
    goalKm: l.cfg.extractionDistanceKm,
    hordeKmh: l.cfg.hordeSpeedKmh,
    leadM: l.cfg.initialLeadMeters,
    gapM: Math.max(0, Math.round(l.gapM)),
    fleeMs: Math.max(0, at - l.goAt),
    debtKm: debtFor(l),
    mods: modsOf(l.cfg),
    cps: l.cps,
    frenzies: l.frenzies,
    minGapM: l.minGapM,
    trace: l.trace,
  };
}

export function modsOf(c: EvacConfig): EvacMod[] {
  const on: Record<EvacMod, boolean> = { surge: c.surgeEnabled, radar: c.noRadarMode, load: c.heavyLoad, hot: c.hotExtraction, cp: c.checkpoints };
  return MODS.filter((m) => on[m]);
}

/** Solo los `TRACE_KEEP` resultados más nuevos conservan sus muestras (el registro está ordenado del más viejo). */
export const keepTraces = (log: EvacResult[]): EvacResult[] =>
  log.map((r, i) => (i < log.length - TRACE_KEEP && r.trace.length ? { ...r, trace: [] } : r));

const fin = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
const DAY = /^\d{4}-\d{2}-\d{2}$/;

/** Un resultado leído del disco o de un respaldo; lo que no cierra se descarta (no se inventa deuda). */
export function parseResult(d: unknown): EvacResult | null {
  if (!isObj(d)) return null;
  if (!fin(d.at) || typeof d.day !== 'string' || !DAY.test(d.day) || !OUTCOMES.includes(d.outcome as EvacOutcome)) return null;
  const nums = ['km', 'goalKm', 'hordeKmh', 'leadM', 'gapM', 'fleeMs', 'debtKm'] as const;
  if (!nums.every((k) => fin(d[k]) && (d[k] as number) >= 0)) return null;
  return {
    at: d.at,
    day: d.day as DayKey,
    runId: typeof d.runId === 'string' && d.runId ? d.runId.slice(0, 64) : null,
    outcome: d.outcome as EvacOutcome,
    km: Math.min(d.km as number, 500),
    goalKm: Math.min(d.goalKm as number, 100),
    hordeKmh: Math.min(d.hordeKmh as number, 50),
    leadM: Math.min(d.leadM as number, 10_000),
    gapM: Math.min(d.gapM as number, 10_000),
    fleeMs: Math.min(d.fleeMs as number, 86_400_000),
    // nunca más que la distancia configurada: un respaldo tocado a mano no hunde a nadie en deuda
    debtKm: d.outcome === 'CAUGHT' ? Math.min(d.debtKm as number, d.goalKm as number, 100) : 0,
    mods: Array.isArray(d.mods) ? MODS.filter((m) => (d.mods as unknown[]).includes(m)) : [],
    cps: fin(d.cps) ? Math.min(CHECKPOINTS.length, Math.max(0, Math.round(d.cps))) : 0,
    frenzies: fin(d.frenzies) ? Math.min(1000, Math.max(0, Math.round(d.frenzies))) : 0,
    minGapM: fin(d.minGapM) ? Math.min(10_000, Math.max(0, Math.round(d.minGapM))) : null,
    trace: parseTrace(d.trace),
  };
}

export function parseLog(d: unknown): EvacResult[] {
  if (!Array.isArray(d)) return [];
  const seen = new Set<number>();
  const out = d
    .map(parseResult)
    .filter((r): r is EvacResult => !!r && !seen.has(r.at) && !!seen.add(r.at))
    .sort((a, b) => a.at - b.at)
    .slice(-MAX_LOG);
  return keepTraces(out);
}

/** Los resultados que cuentan: los de carreras que siguen en el historial, y los que no llegaron a guardarse. */
export const visibleResults = (log: readonly EvacResult[], runIds: ReadonlySet<string>) => log.filter((r) => !r.runId || runIds.has(r.runId));

export interface Tally {
  total: number;
  extracted: number;
  caught: number;
  aborted: number;
  km: number;
  debtKm: number;
}

export function tally(log: readonly EvacResult[]): Tally {
  const t: Tally = { total: log.length, extracted: 0, caught: 0, aborted: 0, km: 0, debtKm: 0 };
  for (const r of log) {
    if (r.outcome === 'EXTRACTED') t.extracted++;
    else if (r.outcome === 'CAUGHT') t.caught++;
    else t.aborted++;
    t.km += r.km;
    t.debtKm += r.debtKm;
  }
  t.km = Math.round(t.km * 1000) / 1000;
  t.debtKm = Math.round(t.debtKm * 10) / 10;
  return t;
}

/** Deuda por día (para el libro de deuda de la app). */
export function debtByDay(log: readonly EvacResult[]): Record<DayKey, number> {
  const out: Record<DayKey, number> = {};
  for (const r of log) if (r.debtKm > 0) out[r.day] = Math.round(((out[r.day] ?? 0) + r.debtKm) * 10) / 10;
  return out;
}
