import { parseRecoveryMark, type RecoveryMark } from '@/core/training/recovery';
import { clampSleepH, isSleepQ, type SleepQ } from '@/core/body/sleep';
import { isIntensity, type Intensity } from '@/core/training/intensity';
import { isJunk } from '@/core/food/junk';
import { clampSteps } from '@/core/body/steps';
import { STORAGE_KEYS } from '@/config/app';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey, isDayKey, type DayKey } from '@/core/time/dates';

export interface FoodEntry {
  id: string;
  ts: number;
  kcal: number;
  label?: string;
  p?: number; // proteína g
  c?: number; // carbohidratos g
  f?: number; // grasa g
  /** chatarra: marca explícita (sin marca se deduce del nombre) */
  junk?: boolean;
}

export interface DayLog {
  food: FoodEntry[];
  waterMl: number;
  sleepH: number | null;
  /** marcas manuales del checklist (pasos/caminata, etc.) */
  checks: Record<string, boolean>;
  /** excusa del día fallado, escrita por el operador (máx. 140) */
  note?: string;
  /** pasos del día (carga manual desde el podómetro) */
  steps?: number;
  /** intensidad elegida para el día (sin valor = estándar) */
  intensity?: Intensity;
  /** calidad del sueño de la noche anterior (1–5) */
  sleepQ?: SleepQ;
  /** día de recuperación declarado */
  recovery?: RecoveryMark;
}

/** Largo máximo de una excusa: corta, sin novela. */
export const EXCUSE_MAX = 140;

export type DaysState = Record<DayKey, DayLog>;

export const emptyDay = (): DayLog => ({ food: [], waterMl: 0, sleepH: null, checks: {} });

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);

function parseFood(v: unknown): FoodEntry | null {
  const f = v as Partial<FoodEntry> | null;
  if (!f || typeof f.id !== 'string' || !num(f.ts) || !num(f.kcal)) return null;
  const out: FoodEntry = { id: f.id, ts: f.ts, kcal: f.kcal };
  if (typeof f.label === 'string') out.label = f.label;
  if (num(f.p)) out.p = f.p;
  if (num(f.c)) out.c = f.c;
  if (num(f.f)) out.f = f.f;
  if (typeof f.junk === 'boolean') out.junk = f.junk;
  return out;
}

export function parseDays(d: unknown): DaysState | null {
  if (typeof d !== 'object' || d === null || Array.isArray(d)) return null;
  const out: DaysState = {};
  for (const [k, v] of Object.entries(d)) {
    if (!isDayKey(k) || typeof v !== 'object' || v === null) continue;
    const r = v as Record<string, unknown>;
    const checks: Record<string, boolean> = {};
    if (r.checks && typeof r.checks === 'object')
      for (const [ck, cv] of Object.entries(r.checks)) if (typeof cv === 'boolean') checks[ck] = cv;
    out[k] = {
      food: Array.isArray(r.food) ? r.food.map(parseFood).filter((x): x is FoodEntry => x !== null) : [],
      waterMl: num(r.waterMl) ? r.waterMl : 0,
      sleepH: num(r.sleepH) ? r.sleepH : null,
      checks,
      ...(typeof r.note === 'string' && r.note.trim() ? { note: r.note.trim().slice(0, EXCUSE_MAX) } : {}),
      ...(num(r.steps) && r.steps > 0 ? { steps: clampSteps(r.steps) } : {}),
      ...(isIntensity(r.intensity) && r.intensity !== 'standard' ? { intensity: r.intensity } : {}),
      ...(isSleepQ(r.sleepQ) ? { sleepQ: r.sleepQ } : {}),
      ...(parseRecoveryMark(r.recovery) ? { recovery: parseRecoveryMark(r.recovery)! } : {}),
    };
  }
  return out;
}

export const daysStore = createPersistedStore<DaysState>({
  key: STORAGE_KEYS.days,
  version: 1,
  initial: {},
  parse: parseDays,
});

export const getDay = (s: DaysState, k: DayKey): DayLog => s[k] ?? emptyDay();

export function updateDay(k: DayKey, fn: (d: DayLog) => DayLog) {
  daysStore.set((s) => ({ ...s, [k]: fn(getDay(s, k)) }));
}

/** Agrega una ingesta y devuelve su id (para deshacer). */
export function addFood(e: Omit<FoodEntry, 'id' | 'ts'>, k: DayKey = dayKey()): string {
  const id = uid();
  updateDay(k, (d) => ({ ...d, food: [...d.food, { ...e, id, ts: Date.now() }] }));
  return id;
}

export const removeFood = (id: string, k: DayKey = dayKey()) =>
  updateDay(k, (d) => ({ ...d, food: d.food.filter((f) => f.id !== id) }));

export const eatenKcal = (d: DayLog) => d.food.reduce((a, f) => a + f.kcal, 0);

export const addWater = (ml: number, k: DayKey = dayKey()) => updateDay(k, (d) => ({ ...d, waterMl: Math.max(0, Math.min(10_000, d.waterMl + ml)) }));
export const setSleep = (h: number | null, k: DayKey = dayKey()) => updateDay(k, (d) => ({ ...d, sleepH: h === null ? null : clampSleepH(h) }));
/** Calidad de la noche (null la borra). */
export const setSleepQ = (q: SleepQ | null, k: DayKey = dayKey()) =>
  updateDay(k, (d) => {
    const { sleepQ: _old, ...rest } = d;
    return q === null ? rest : { ...rest, sleepQ: q };
  });
export const setNote = (text: string, k: DayKey) =>
  updateDay(k, (d) => {
    const t = text.trim().slice(0, EXCUSE_MAX);
    const { note: _old, ...rest } = d;
    return t ? { ...rest, note: t } : rest;
  });
export const setJunk = (id: string, junk: boolean, k: DayKey = dayKey()) =>
  updateDay(k, (d) => ({ ...d, food: d.food.map((f) => (f.id === id ? { ...f, junk } : f)) }));
/** ¿Hubo chatarra ese día? */
export const junkOn = (s: DaysState, k: DayKey) => getDay(s, k).food.some(isJunk);
/** Total de pasos del día (0 lo borra). */
export const setSteps = (n: number, k: DayKey = dayKey()) =>
  updateDay(k, (d) => {
    const { steps: _old, ...rest } = d;
    const v = clampSteps(n);
    return v > 0 ? { ...rest, steps: v } : rest;
  });
export const addSteps = (delta: number, k: DayKey = dayKey()) => setSteps((getDayNow(k).steps ?? 0) + delta, k);
const getDayNow = (k: DayKey) => getDay(daysStore.get(), k);
/** Intensidad del día (estándar no se guarda). */
export const setIntensity = (i: Intensity, k: DayKey = dayKey()) =>
  updateDay(k, (d) => {
    const { intensity: _old, ...rest } = d;
    return i === 'standard' ? rest : { ...rest, intensity: i };
  });
export const intensityOf = (s: DaysState, k: DayKey): Intensity => s[k]?.intensity ?? 'standard';
/** Marca o desmarca el día de recuperación. */
export const setRecovery = (m: RecoveryMark | null, k: DayKey = dayKey()) =>
  updateDay(k, (d) => {
    const { recovery: _old, ...rest } = d;
    return m ? { ...rest, recovery: m } : rest;
  });
export const setCheck = (name: string, v: boolean, k: DayKey = dayKey()) => updateDay(k, (d) => ({ ...d, checks: { ...d.checks, [name]: v } }));
