import type { RunRecord } from '@/core/run/record';
import { addDays, weekStart, type DayKey } from '@/core/time/dates';

export type RunRecordKind = 'best1k' | 'best5k' | 'longest' | 'bestPace';

export interface RunPR {
  kind: RunRecordKind;
  value: number; // ms (1k/5k), m (longest), s/km (pace)
  runId: string;
  date: DayKey;
}

export type RunPRs = Record<RunRecordKind, RunPR | null>;

/** Ritmo medio récord sólo cuenta en carreras de al menos 3 km. */
export const PACE_MIN_M = 3000;

type Pick = { kind: RunRecordKind; get: (r: RunRecord) => number | null; better: (a: number, b: number) => boolean };

const KINDS: readonly Pick[] = [
  { kind: 'best1k', get: (r) => r.best1kMs, better: (a, b) => a < b },
  { kind: 'best5k', get: (r) => r.best5kMs, better: (a, b) => a < b },
  { kind: 'longest', get: (r) => (r.distanceM > 0 ? r.distanceM : null), better: (a, b) => a > b },
  { kind: 'bestPace', get: (r) => (r.distanceM >= PACE_MIN_M ? r.avgPaceS : null), better: (a, b) => a < b },
];

export function runRecords(runs: readonly RunRecord[]): RunPRs {
  const out: RunPRs = { best1k: null, best5k: null, longest: null, bestPace: null };
  // Más vieja primero: ante empate conserva el récord original.
  const ordered = [...runs].sort((a, b) => a.startedAt - b.startedAt);
  for (const k of KINDS) {
    for (const r of ordered) {
      const v = k.get(r);
      if (v === null || !Number.isFinite(v) || v <= 0) continue;
      const cur = out[k.kind];
      if (!cur || k.better(v, cur.value)) out[k.kind] = { kind: k.kind, value: v, runId: r.id, date: r.date };
    }
  }
  return out;
}

export interface Broken {
  kind: RunRecordKind;
  value: number;
  previous: number;
}

/** Récords que `runId` mejoró respecto de las carreras anteriores (sin contar la primera marca). */
export function brokenBy(runs: readonly RunRecord[], runId: string): Broken[] {
  const run = runs.find((r) => r.id === runId);
  if (!run) return [];
  const before = runRecords(runs.filter((r) => r.id !== runId && r.startedAt < run.startedAt));
  const out: Broken[] = [];
  for (const k of KINDS) {
    const v = k.get(run);
    const prev = before[k.kind];
    if (v !== null && v > 0 && prev && k.better(v, prev.value)) out.push({ kind: k.kind, value: v, previous: prev.value });
  }
  return out;
}

/** Récords que una carrera tiene vigentes. */
export const heldBy = (prs: RunPRs, runId: string): RunRecordKind[] =>
  (Object.values(prs).filter((p) => p && p.runId === runId) as RunPR[]).map((p) => p.kind);

export interface WeekLoss {
  kg: number;
  from: DayKey; // lunes
  to: DayKey; // domingo
}

/**
 * Mejor semana (lunes→domingo): último pesaje previo a la semana (o el primero de la
 * semana si no hay previo) contra el último pesaje de la semana.
 */
export function bestWeekLoss(weights: readonly { date: DayKey; kg: number }[], today: DayKey): WeekLoss | null {
  if (weights.length < 2) return null;
  let best: WeekLoss | null = null;
  const lastWeek = weekStart(today);
  for (let ws = weekStart(weights[0]!.date); ws <= lastWeek; ws = addDays(ws, 7)) {
    const we = addDays(ws, 6);
    const prior = weights.filter((w) => w.date < ws).pop();
    const inWeek = weights.filter((w) => w.date >= ws && w.date <= we);
    const base = prior ?? inWeek[0];
    const end = inWeek[inWeek.length - 1];
    if (!base || !end || base === end) continue;
    const kg = Math.round((base.kg - end.kg) * 10) / 10;
    if (kg > 0 && (!best || kg > best.kg)) best = { kg, from: ws, to: we };
  }
  return best;
}
