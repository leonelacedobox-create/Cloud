import { isDayKey, type DayKey } from '@/core/time/dates';

export const MEASURE_KEYS = ['waist', 'chest', 'thigh', 'hip'] as const;
export type MeasureKey = (typeof MEASURE_KEYS)[number];

export const MEASURE_LABEL: Record<MeasureKey, string> = { waist: 'Cintura', chest: 'Pecho', thigh: 'Pierna', hip: 'Cadera' };
export const MEASURE_HINT: Record<MeasureKey, string> = {
  waist: 'A la altura del ombligo, sin meter panza',
  chest: 'Por los pezones, brazos abajo',
  thigh: 'Muslo, el punto más ancho',
  hip: 'Cola, el punto más ancho',
};

/** Rango creíble en cm: fuera de esto es un error de tipeo. */
export const MEASURE_MIN = 20;
export const MEASURE_MAX = 250;

export type MeasureValues = Partial<Record<MeasureKey, number>>;

export interface MeasureEntry extends MeasureValues {
  date: DayKey;
  ts: number;
}

const okCm = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v) && v >= MEASURE_MIN && v <= MEASURE_MAX;

export function validateCm(v: number | null): string | null {
  if (v === null) return null;
  return okCm(v) ? null : `Entre ${MEASURE_MIN} y ${MEASURE_MAX} cm`;
}

export function parseMeasures(d: unknown): MeasureEntry[] | null {
  if (!Array.isArray(d)) return null;
  const out: MeasureEntry[] = [];
  for (const e of d) {
    const r = e as Record<string, unknown> | null;
    if (!r || !isDayKey(r.date) || typeof r.ts !== 'number') continue;
    const x: MeasureEntry = { date: r.date, ts: r.ts };
    for (const k of MEASURE_KEYS) if (okCm(r[k])) x[k] = r[k] as number;
    if (MEASURE_KEYS.some((k) => x[k] !== undefined)) out.push(x);
  }
  return out.sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0));
}

/** Una entrada por día: los valores nuevos pisan a los del mismo día; los que no se cargaron quedan. */
export function upsertMeasures(list: readonly MeasureEntry[], date: DayKey, values: MeasureValues, ts: number): MeasureEntry[] {
  const clean: MeasureValues = {};
  for (const k of MEASURE_KEYS) if (okCm(values[k])) clean[k] = Math.round(values[k]! * 10) / 10;
  if (!Object.keys(clean).length) return [...list];
  const prev = list.find((e) => e.date === date);
  const next: MeasureEntry = { ...(prev ?? {}), ...clean, date, ts };
  return [...list.filter((e) => e.date !== date), next].sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0));
}

export interface MeasureLine {
  key: MeasureKey;
  current: number | null;
  date: DayKey | null;
  /** contra la medición anterior de esa misma medida */
  delta: number | null;
  /** contra la primera */
  total: number | null;
  n: number;
}

const r1 = (v: number) => Math.round(v * 10) / 10;

/** Resumen por medida: última, cambio contra la anterior y contra la primera. */
export function measureLines(list: readonly MeasureEntry[]): MeasureLine[] {
  return MEASURE_KEYS.map((key) => {
    const xs = list.filter((e) => e[key] !== undefined);
    const last = xs[xs.length - 1];
    if (!last) return { key, current: null, date: null, delta: null, total: null, n: 0 };
    const cur = last[key]!;
    const prev = xs[xs.length - 2];
    return { key, current: cur, date: last.date, delta: prev ? r1(cur - prev[key]!) : null, total: xs.length > 1 ? r1(cur - xs[0]![key]!) : null, n: xs.length };
  });
}

export const latestMeasure = (list: readonly MeasureEntry[], key: MeasureKey): number | null => {
  for (let i = list.length - 1; i >= 0; i--) if (list[i]![key] !== undefined) return list[i]![key]!;
  return null;
};
