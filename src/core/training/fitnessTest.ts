import type { Goal } from '@/core/run/goal';
import type { RunRecord } from '@/core/run/record';
import type { DayKey } from '@/core/time/dates';
import { dec, int } from '@/core/format/number';

/** Prueba de esfuerzo: 1 km a fondo o 12 minutos a fondo (Cooper). Corta sola al llegar. */
export type TestKind = 'km1' | 'cooper12';
export const TEST_KINDS: readonly TestKind[] = ['km1', 'cooper12'];
export const isTestKind = (v: unknown): v is TestKind => v === 'km1' || v === 'cooper12';

export const TEST_LABEL: Record<TestKind, string> = { km1: 'Test de 1 km', cooper12: 'Test de Cooper (12 min)' };
export const TEST_SHORT: Record<TestKind, string> = { km1: '1 km', cooper12: '12 min' };
export const TEST_HOW: Record<TestKind, string> = {
  km1: '1 km a fondo, en plano. Corta solo al llegar al kilómetro: lo que mide es tu tiempo.',
  cooper12: '12 minutos a fondo, en plano. Corta solo a las 12:00: lo que mide es cuánto cubriste.',
};
export const TEST_GOAL: Record<TestKind, Goal> = {
  km1: { type: 'distance', value: 1000 },
  cooper12: { type: 'time', value: 720_000 },
};
export const COOPER_MS = 720_000;

/** Cooper (1968): VO₂máx ≈ (metros en 12 min − 504,9) / 44,73. */
export const vo2Cooper = (m: number) => Math.round(((m - 504.9) / 44.73) * 10) / 10;
/** 1 km a fondo ≈ velocidad aeróbica máxima: ecuación de carrera del ACSM (0,2 × m/min + 3,5). */
export const vo2Km1 = (ms: number) => Math.round((0.2 * (1000 / (ms / 60_000)) + 3.5) * 10) / 10;

export interface TestResult {
  runId: string;
  date: DayKey;
  ts: number;
  kind: TestKind;
  /** km1: tiempo del km; cooper: 12 min */
  timeMs: number;
  /** km1: 1000; cooper: metros cubiertos */
  distanceM: number;
  vo2: number;
  valid: boolean;
  /** por qué no vale */
  why?: string;
}

/** Resultado de una carrera marcada como prueba (null si no lo es). */
export function testResult(r: RunRecord): TestResult | null {
  if (!r.test) return null;
  const base = { runId: r.id, date: r.date, ts: r.startedAt, kind: r.test };
  if (r.test === 'km1') {
    const t = r.splitsMs[0] ?? (r.distanceM >= 990 ? (r.durationMs * 1000) / r.distanceM : null);
    if (t === null || r.distanceM < 990) return { ...base, timeMs: r.durationMs, distanceM: r.distanceM, vo2: 0, valid: false, why: `Cortaste a los ${int(r.distanceM)} m: no llegaste al km.` };
    if (t < 140_000) return { ...base, timeMs: t, distanceM: 1000, vo2: 0, valid: false, why: 'Menos de 2:20 el km: GPS roto o en vehículo.' };
    return { ...base, timeMs: Math.round(t), distanceM: 1000, vo2: vo2Km1(t), valid: true };
  }
  if (r.durationMs < COOPER_MS - 30_000)
    return { ...base, timeMs: r.durationMs, distanceM: r.distanceM, vo2: 0, valid: false, why: `Cortaste a los ${Math.floor(r.durationMs / 60_000)} min: son 12.` };
  // si se pasó (cierre tardío), se lleva a 12 min
  const d = r.durationMs > COOPER_MS ? (r.distanceM * COOPER_MS) / r.durationMs : r.distanceM;
  if (d > 5000) return { ...base, timeMs: COOPER_MS, distanceM: d, vo2: 0, valid: false, why: 'Más de 5 km en 12 min: GPS roto o en vehículo.' };
  return { ...base, timeMs: COOPER_MS, distanceM: Math.round(d), vo2: Math.max(0, vo2Cooper(d)), valid: true };
}

/** Pruebas válidas, de la más vieja a la más nueva. */
export function testHistory(runs: readonly RunRecord[], kind?: TestKind): TestResult[] {
  const out: TestResult[] = [];
  for (const r of runs) {
    const t = testResult(r);
    if (t?.valid && (!kind || t.kind === kind)) out.push(t);
  }
  return out.sort((a, b) => a.ts - b.ts);
}

export type Vo2Band = 'poor' | 'low' | 'fair' | 'good' | 'great' | 'elite';
/** Bandas generales de adulto (sin edad ni sexo cargados: referencia, no diagnóstico). */
const BANDS: [number, Vo2Band][] = [
  [54, 'elite'],
  [48, 'great'],
  [42, 'good'],
  [36, 'fair'],
  [30, 'low'],
];
export const vo2Band = (v: number): Vo2Band => BANDS.find(([min]) => v >= min)?.[1] ?? 'poor';
export const BAND_LABEL: Record<Vo2Band, string> = { poor: 'Muy bajo', low: 'Bajo', fair: 'Regular', good: 'Bueno', great: 'Muy bueno', elite: 'Élite' };
export const BAND_TONE: Record<Vo2Band, 'alert' | 'active' | 'ok'> = { poor: 'alert', low: 'alert', fair: 'active', good: 'ok', great: 'ok', elite: 'ok' };

/** Cambio contra la prueba anterior del mismo tipo: positivo = mejor. */
export function testDelta(cur: TestResult, prev: TestResult | undefined) {
  if (!prev || prev.kind !== cur.kind) return null;
  return {
    vo2: Math.round((cur.vo2 - prev.vo2) * 10) / 10,
    /** km1: segundos ganados; cooper: metros ganados */
    gain: cur.kind === 'km1' ? Math.round((prev.timeMs - cur.timeMs) / 1000) : Math.round(cur.distanceM - prev.distanceM),
    days: Math.round((cur.ts - prev.ts) / 86_400_000),
  };
}

export const fmtTestTime = (ms: number) => {
  const s = Math.round(ms / 1000);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
};

/** Lo que mide cada prueba, en texto corto. */
export const testMark = (t: TestResult) => (t.kind === 'km1' ? fmtTestTime(t.timeMs) : `${dec(t.distanceM / 1000, 2)} km`);

/** Cada cuánto conviene repetirla: una vez por mes. */
export const TEST_EVERY_DAYS = 28;
