import { daysBetween, type DayKey } from '@/core/time/dates';

export type MilestoneStep = 2 | 3;
export const isMilestoneStep = (v: unknown): v is MilestoneStep => v === 2 || v === 3;

interface Milestone {
  /** número de hito (1, 2, …) */
  n: number;
  /** kg bajados al cruzarlo */
  lostKg: number;
  /** peso del hito */
  kg: number;
  /** día en que se cruzó por primera vez, null si todavía no */
  day: DayKey | null;
  /** días que llevó desde el hito anterior (o desde el arranque) */
  tookDays: number | null;
  /** el último hito es la meta (puede no ser múltiplo del paso) */
  final: boolean;
}

interface Point {
  date: DayKey;
  kg: number;
}

const MAX_MILESTONES = 250;

/**
 * Metas intermedias: un hito cada 2 o 3 kg desde el peso inicial hasta la meta (la meta es el último).
 * Se alcanza el primer día que un pesaje queda en o por debajo del hito, y no se pierde aunque vuelvas a subir.
 */
export function milestones(points: readonly Point[], startKg: number, targetKg: number, start: DayKey, step: MilestoneStep): Milestone[] {
  const total = Math.round((startKg - targetKg) * 10) / 10;
  if (!(total > 0)) return [];
  const out: Milestone[] = [];
  const sorted = [...points].sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0));
  let prevDay: DayKey = start;
  // tope: con datos reales son ≤ 160 (350 → 30 kg de a 2); un perfil dañado no puede dar millones
  for (let n = 1; n <= MAX_MILESTONES; n++) {
    const lost = Math.min(total, n * step);
    const kg = Math.round((startKg - lost) * 10) / 10;
    const hit = sorted.find((p) => p.date >= start && p.kg <= kg + 1e-9);
    const day = hit ? hit.date : null;
    out.push({ n, lostKg: lost, kg, day, tookDays: day ? daysBetween(prevDay, day) : null, final: lost >= total });
    if (day) prevDay = day;
    if (lost >= total) break;
  }
  return out;
}

/** Próximo hito sin cruzar y cuánto falta para él desde el peso actual. */
export function nextMilestone(ms: readonly Milestone[], currentKg: number): { m: Milestone; leftKg: number } | null {
  const m = ms.find((x) => !x.day);
  return m ? { m, leftKg: Math.round(Math.max(0, currentKg - m.kg) * 10) / 10 } : null;
}

/** Hitos que se cruzaron con este pesaje (para festejar). */
export const newlyReached = (before: readonly Milestone[], after: readonly Milestone[]) => after.filter((a) => a.day && !before.find((b) => b.n === a.n)?.day);
