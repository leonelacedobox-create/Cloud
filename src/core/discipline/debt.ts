import { addDays, weekStart, type DayKey } from '@/core/time/dates';
import type { DayVerdict } from './verdict';

/** Interés por semana impaga: la deuda vieja crece. */
export const DEBT_INTEREST = 0.2;

export interface DebtEvent {
  day: DayKey;
  /** evac: baja en combate con «Deuda si te atrapan» (add-on de evacuación) */
  kind: 'penalty' | 'payment' | 'interest' | 'evac';
  km: number;
}

export interface DebtInfo {
  debtKm: number;
  overdueWeeks: number;
  /** domingo de la semana actual: plazo para pagar sin interés */
  dueDay: DayKey;
  events: DebtEvent[];
}

const r1 = (v: number) => Math.round(v * 10) / 10;

/**
 * Libro de deuda cronológico.
 * - Cada día fallado suma su castigo al cerrar el día.
 * - Los km corridos pagan la deuda existente (por encima de `baseKmPerDay` obligatorio).
 * - Cada lunes, la deuda impaga crece un 20%.
 * - `extra`: castigos que no esperan al cierre del día (bajas en combate). Caen el mismo día, después de lo que ese
 *   día pagó: los km de esa jornada ya saldaron lo anterior; desde el día siguiente, los km pagan también esto.
 */
export function computeDebt(
  ledger: Readonly<Record<DayKey, DayVerdict>>,
  kmOn: (day: DayKey) => number,
  startDay: DayKey,
  today: DayKey,
  baseKmPerDay = 0,
  extra: Readonly<Record<DayKey, number>> = {},
): DebtInfo {
  let debt = 0;
  let overdue = 0;
  const events: DebtEvent[] = [];
  for (let d = startDay; d <= today; d = addDays(d, 1)) {
    if (d > startDay && weekStart(d) === d) {
      if (debt > 0) {
        const add = r1(debt * DEBT_INTEREST);
        debt = r1(debt + add);
        overdue++;
        if (add > 0) events.push({ day: d, kind: 'interest', km: add });
      } else overdue = 0;
    }
    const pay = Math.min(debt, Math.max(0, kmOn(d) - baseKmPerDay));
    if (pay > 0) {
      debt = r1(debt - pay);
      events.push({ day: d, kind: 'payment', km: r1(pay) });
    }
    const v = ledger[d];
    if (d < today && v?.status === 'fail' && v.penaltyKm > 0) {
      debt = r1(debt + v.penaltyKm);
      events.push({ day: d, kind: 'penalty', km: v.penaltyKm });
    }
    const x = extra[d] ?? 0;
    if (x > 0) {
      debt = r1(debt + x);
      events.push({ day: d, kind: 'evac', km: r1(x) });
    }
  }
  return { debtKm: Math.max(0, debt), overdueWeeks: overdue, dueDay: addDays(weekStart(today), 6), events };
}
