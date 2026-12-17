/** Modo enfoque total: bloques con tiempo, sin navegación ni avisos menores. Lógica pura. */
import { addDays, dayKey, isDayKey, type DayKey } from '@/core/time/dates';

export const FOCUS_BLOCKS = [15, 25, 45, 60, 90] as const;
export type FocusMinutes = (typeof FOCUS_BLOCKS)[number];
export const isFocusMinutes = (v: unknown): v is FocusMinutes => FOCUS_BLOCKS.includes(v as FocusMinutes);
export const DEFAULT_FOCUS: FocusMinutes = 25;
/** Registro guardado: lo justo para estadísticas de dos meses. */
export const FOCUS_LOG_MAX = 120;

export interface FocusSession {
  startedAt: number;
  minutes: FocusMinutes;
  /** veces que la app quedó en segundo plano durante el bloque */
  leaves: number;
  /** avisos menores que no saltaron (quedaron en la campana) */
  muted: number;
}

export interface FocusEntry {
  date: DayKey;
  /** inicio (ms) */
  ts: number;
  /** minutos hechos */
  min: number;
  done: boolean;
  leaves: number;
}

export const blockMs = (s: Pick<FocusSession, 'minutes'>) => s.minutes * 60_000;

export function focusProgress(s: FocusSession, now: number) {
  const total = blockMs(s);
  const elapsed = Math.min(total, Math.max(0, now - s.startedAt));
  return { elapsedMs: elapsed, remainingMs: total - elapsed, pct: elapsed / total, done: elapsed >= total };
}

/** «24:59», «1:30:00». */
export function fmtClock(ms: number): string {
  const s = Math.ceil(Math.max(0, ms) / 1000);
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const r = s % 60;
  const mm = h ? String(m).padStart(2, '0') : String(m);
  return `${h ? `${h}:` : ''}${mm}:${String(r).padStart(2, '0')}`;
}

/** Cierra la sesión en una entrada del registro (abandonada si no llegó al final). */
export function closeSession(s: FocusSession, now: number): FocusEntry {
  const p = focusProgress(s, now);
  return { date: dayKey(new Date(s.startedAt)), ts: s.startedAt, min: Math.floor(p.elapsedMs / 60_000), done: p.done, leaves: s.leaves };
}

export const appendLog = (log: readonly FocusEntry[], e: FocusEntry): FocusEntry[] => [...log, e].slice(-FOCUS_LOG_MAX);

export interface FocusStats {
  todayBlocks: number;
  todayMin: number;
  weekMin: number;
  /** bloques cumplidos sobre los empezados (últimos 7 días), null sin bloques */
  weekRate: number | null;
}

export function focusStats(log: readonly FocusEntry[], today: DayKey): FocusStats {
  const from = addDays(today, -6);
  const week = log.filter((e) => e.date >= from && e.date <= today);
  const td = week.filter((e) => e.date === today);
  return {
    todayBlocks: td.filter((e) => e.done).length,
    todayMin: td.reduce((a, e) => a + e.min, 0),
    weekMin: week.reduce((a, e) => a + e.min, 0),
    weekRate: week.length ? week.filter((e) => e.done).length / week.length : null,
  };
}

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v) && v >= 0;

export function parseSession(v: unknown): FocusSession | null {
  const s = v as Partial<FocusSession> | null;
  if (!s || !num(s.startedAt) || !isFocusMinutes(s.minutes)) return null;
  return { startedAt: s.startedAt, minutes: s.minutes, leaves: num(s.leaves) ? Math.floor(s.leaves) : 0, muted: num(s.muted) ? Math.floor(s.muted) : 0 };
}

export function parseLog(v: unknown): FocusEntry[] {
  if (!Array.isArray(v)) return [];
  const out: FocusEntry[] = [];
  for (const x of v) {
    const e = x as Partial<FocusEntry> | null;
    if (e && isDayKey(e.date) && num(e.ts) && num(e.min) && typeof e.done === 'boolean') out.push({ date: e.date, ts: e.ts, min: Math.min(90, Math.floor(e.min)), done: e.done, leaves: num(e.leaves) ? Math.floor(e.leaves) : 0 });
  }
  return out.slice(-FOCUS_LOG_MAX);
}
