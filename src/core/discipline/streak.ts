import { addDays, type DayKey } from '@/core/time/dates';
import type { DayVerdict } from './verdict';

export interface StreakInfo {
  current: number;
  best: number;
  /** true si ayer se cortó (racha en 0, mostrar en rojo) */
  broken: boolean;
  /** hoy ya cumple déficit + entrenamiento (cuenta provisoria) */
  todayDone: boolean;
}

/**
 * Racha: días consecutivos 'ok' terminando ayer (+ hoy si ya cumplió).
 * Un día 'void' no suma ni corta. Un 'fail' corta.
 */
export function computeStreak(ledger: Readonly<Record<DayKey, DayVerdict>>, today: DayKey, todayVerdict: DayVerdict | null, startDay: DayKey): StreakInfo {
  const days = Object.keys(ledger).sort();
  let best = 0;
  let run = 0;
  for (const d of days) {
    if (d >= today) break;
    const v = ledger[d]!;
    if (v.status === 'ok') best = Math.max(best, ++run);
    else if (v.status === 'fail') run = 0;
  }
  let current = 0;
  let broken = false;
  for (let d = addDays(today, -1); d >= startDay; d = addDays(d, -1)) {
    const v = ledger[d];
    if (!v) break;
    if (v.status === 'void') continue;
    if (v.status === 'fail') {
      broken = current === 0;
      break;
    }
    current++;
  }
  const todayDone = todayVerdict?.status === 'ok';
  if (todayDone) current++;
  return { current, best: Math.max(best, current), broken: broken && !todayDone, todayDone };
}
