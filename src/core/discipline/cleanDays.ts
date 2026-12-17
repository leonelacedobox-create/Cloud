import { addDays, type DayKey } from '@/core/time/dates';
import type { DayVerdict } from './verdict';

export interface CleanInfo {
  /** días limpios seguidos terminando ayer (+ hoy si sigue limpio y registrado) */
  current: number;
  best: number;
  /** total de días limpios en la misión */
  total: number;
  /** hoy, hasta ahora: registrado, dentro del límite y sin chatarra */
  todayClean: boolean;
  /** hoy ya comiste chatarra */
  todayJunk: boolean;
}

/** Día limpio: comida registrada, sin pasarse del límite y sin una sola chatarra. */
export const isCleanDay = (v: DayVerdict | undefined, junk: boolean) => !!v && v.status !== 'void' && v.logged && v.deficitOk && !junk;

/**
 * Contador de días limpios. Los días sin juzgar (sin biometría) no suman ni cortan; un día sin registro corta
 * (sin registro no hay forma de saber si fue limpio).
 */
export function cleanDays(ledger: Readonly<Record<DayKey, DayVerdict>>, junkOn: (d: DayKey) => boolean, start: DayKey, today: DayKey, todayVerdict: DayVerdict | null): CleanInfo {
  let best = 0;
  let run = 0;
  let total = 0;
  for (let d = start; d < today; d = addDays(d, 1)) {
    const v = ledger[d];
    if (v?.status === 'void') continue;
    if (isCleanDay(v, junkOn(d))) {
      total++;
      best = Math.max(best, ++run);
    } else run = 0;
  }
  const todayJunk = junkOn(today);
  const todayClean = isCleanDay(todayVerdict ?? undefined, todayJunk);
  const current = run + (todayClean ? 1 : 0);
  return { current, best: Math.max(best, current), total: total + (todayClean ? 1 : 0), todayClean, todayJunk };
}
