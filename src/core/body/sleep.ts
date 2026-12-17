import { SLEEP_MIN_H } from '@/core/discipline/checklist';
import { addDays, type DayKey } from '@/core/time/dates';

/** Calidad del sueño, 1 a 5. */
export type SleepQ = 1 | 2 | 3 | 4 | 5;
export const SLEEP_QS: readonly SleepQ[] = [1, 2, 3, 4, 5];
export const isSleepQ = (v: unknown): v is SleepQ => v === 1 || v === 2 || v === 3 || v === 4 || v === 5;
export const SLEEP_Q_LABEL: Record<SleepQ, string> = { 1: 'Pésima', 2: 'Mala', 3: 'Regular', 4: 'Buena', 5: 'Profunda' };

export const SLEEP_GOAL_H = SLEEP_MIN_H;
export const SLEEP_MAX_H = 16;
/** 7,5 → «7:30». */
export const fmtSleepH = (h: number) => `${Math.floor(h)}:${String(Math.round((h % 1) * 60)).padStart(2, '0')}`;
export const clampSleepH = (h: number) => Math.max(0, Math.min(SLEEP_MAX_H, Math.round(h * 4) / 4));

/** Horas entre acostarse y levantarse (HH:MM), cruzando medianoche si hace falta. */
export function hoursBetween(bed: string, wake: string): number | null {
  const m = (s: string) => {
    const r = /^(\d{1,2}):(\d{2})$/.exec(s);
    if (!r) return null;
    const h = Number(r[1]);
    const mm = Number(r[2]);
    return h < 24 && mm < 60 ? h * 60 + mm : null;
  };
  const a = m(bed);
  const b = m(wake);
  if (a === null || b === null) return null;
  const mins = (b - a + 1440) % 1440;
  return mins === 0 ? null : clampSleepH(mins / 60);
}

/**
 * Puntaje de la noche (0–100): 70 por las horas (llega al tope con 8 h) y 30 por la calidad.
 * Sin calidad cargada, cuenta como regular.
 */
export function sleepScore(h: number, q: SleepQ | undefined): number {
  const hp = Math.min(1, h / 8) * 70;
  const qp = ((q ?? 3) / 5) * 30;
  return Math.round(hp + qp);
}

export interface Night {
  day: DayKey;
  h: number;
  q?: SleepQ;
}

/** Semana de sueño: promedio, deuda contra 7 h y noches cargadas (las 7 noches que terminan hoy). */
export function sleepWeek(nights: (day: DayKey) => { h: number | null; q?: SleepQ }, today: DayKey) {
  const list: Night[] = [];
  for (let i = 6; i >= 0; i--) {
    const day = addDays(today, -i);
    const n = nights(day);
    if (n.h !== null) list.push({ day, h: n.h, ...(n.q ? { q: n.q } : {}) });
  }
  const avgH = list.length ? list.reduce((a, n) => a + n.h, 0) / list.length : null;
  const qs = list.filter((n) => n.q).map((n) => n.q!);
  const avgQ = qs.length ? qs.reduce((a, q) => a + q, 0) / qs.length : null;
  const debtH = list.reduce((a, n) => a + Math.max(0, SLEEP_GOAL_H - n.h), 0);
  const short = list.filter((n) => n.h < SLEEP_GOAL_H).length;
  return { list, avgH, avgQ, debtH, short };
}

export type SleepLevel = 'none' | 'debt' | 'short' | 'ok';
export function sleepLevel(w: ReturnType<typeof sleepWeek>): SleepLevel {
  if (!w.list.length) return 'none';
  if (w.debtH >= 5) return 'debt';
  if (w.avgH !== null && w.avgH < SLEEP_GOAL_H) return 'short';
  return 'ok';
}
export const SLEEP_LEVEL_TEXT: Record<SleepLevel, string> = {
  none: 'Sin noches cargadas. Lo que no se mide no se corrige.',
  debt: 'Deuda de sueño grave: el rendimiento y el hambre lo pagan.',
  short: 'Dormís menos de 7 h de promedio: recuperación a medias.',
  ok: 'Sueño en orden. Base para entrenar fuerte.',
};
