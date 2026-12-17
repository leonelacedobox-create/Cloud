import { addDays, type DayKey } from '@/core/time/dates';
import type { DayVerdict } from './verdict';

/** Índice de disciplina en una ventana: días cumplidos sobre días juzgados (cumplidos + fallados). */
export interface IndexWindow {
  ok: number;
  fail: number;
  /** 0–100, null si todavía no hay ningún día juzgado */
  pct: number | null;
}

export interface DisciplineIndex {
  /** desde el arranque de la misión */
  total: IndexWindow;
  /** últimos 30 días */
  last30: IndexWindow;
  /** desde el arranque de la campaña actual (null si no hay campaña) */
  campaign: IndexWindow | null;
  /** variación del total contra ayer (puntos), null si no se puede comparar */
  delta: number | null;
}

export type IndexTone = 'ok' | 'active' | 'alert' | 'line';

/** ≥80 verde, ≥50 ámbar, menos rojo. Sin datos, neutro. */
export const indexTone = (pct: number | null): IndexTone => (pct === null ? 'line' : pct >= 80 ? 'ok' : pct >= 50 ? 'active' : 'alert');

function windowOf(ledger: Readonly<Record<DayKey, DayVerdict>>, from: DayKey, today: DayKey, todayOk: boolean): IndexWindow {
  let ok = 0;
  let fail = 0;
  for (const [d, v] of Object.entries(ledger)) {
    if (d < from || d >= today) continue;
    if (v.status === 'ok') ok++;
    else if (v.status === 'fail') fail++;
  }
  // Hoy cuenta sólo si ya está cumplido: un día abierto no se juzga como fallado.
  if (todayOk && today >= from) ok++;
  const n = ok + fail;
  return { ok, fail, pct: n ? Math.round((ok / n) * 1000) / 10 : null };
}

/**
 * Índice de Disciplina (ID): % de días cumplidos contra días con excusas o desvíos.
 * Los días sin datos para juzgar (void) no suman ni restan. Hoy entra sólo si ya está cumplido.
 */
export function disciplineIndex(
  ledger: Readonly<Record<DayKey, DayVerdict>>,
  today: DayKey,
  start: DayKey,
  todayVerdict: DayVerdict | null,
  campaignStart: DayKey | null = null,
): DisciplineIndex {
  const todayOk = todayVerdict?.status === 'ok';
  const total = windowOf(ledger, start, today, todayOk);
  const from30 = addDays(today, -29);
  const last30 = windowOf(ledger, from30 > start ? from30 : start, today, todayOk);
  const campaign = campaignStart ? windowOf(ledger, campaignStart > start ? campaignStart : start, today, todayOk) : null;
  const prev = windowOf(ledger, start, addDays(today, -1), false);
  const delta = total.pct !== null && prev.pct !== null ? Math.round((total.pct - prev.pct) * 10) / 10 : null;
  return { total, last30, campaign, delta };
}
