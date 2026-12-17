import { addDays, type DayKey } from '@/core/time/dates';
import type { DayVerdict, FailReason } from './verdict';

export interface ExcuseRow {
  day: DayKey;
  reasons: FailReason[];
  penaltyKm: number;
  note: string | null;
  shield: boolean;
}

/** Días para atrás en los que se pide la excusa de un fallo sin escribir. */
export const EXCUSE_WINDOW = 7;

/** Historial de días fallados (más reciente primero) con la excusa escrita, si hay. */
export function excuseLog(ledger: Readonly<Record<DayKey, DayVerdict>>, noteOf: (d: DayKey) => string | undefined, start: DayKey, today: DayKey): ExcuseRow[] {
  return Object.values(ledger)
    .filter((v) => v.status === 'fail' && v.day >= start && v.day < today)
    .sort((a, b) => (a.day < b.day ? 1 : -1))
    .map((v) => ({ day: v.day, reasons: v.reasons, penaltyKm: v.penaltyKm, note: noteOf(v.day) ?? null, shield: !!v.shield }));
}

/** El fallo más reciente de la última semana que todavía no tiene excusa escrita. */
export function pendingExcuse(rows: readonly ExcuseRow[], today: DayKey): ExcuseRow | null {
  const from = addDays(today, -EXCUSE_WINDOW);
  return rows.find((r) => r.day >= from && !r.note) ?? null;
}

/** Excusas más repetidas por motivo de fallo: cuál es tu talón de Aquiles. */
export function reasonCounts(rows: readonly ExcuseRow[]): { reason: FailReason; n: number }[] {
  const m = new Map<FailReason, number>();
  for (const r of rows) for (const x of r.reasons) m.set(x, (m.get(x) ?? 0) + 1);
  return [...m.entries()].map(([reason, n]) => ({ reason, n })).sort((a, b) => b.n - a.n);
}
