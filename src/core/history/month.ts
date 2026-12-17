/** Calendario mensual: grilla lunes→domingo con el veredicto, los km y el pesaje de cada día. Lógica pura. */
import { cellState, type CellState } from '@/core/discipline/heatmap';
import type { DayVerdict } from '@/core/discipline/verdict';
import { lastOnOrBefore, onDate } from '@/core/time/byDate';
import { addDays, weekStart, type DayKey } from '@/core/time/dates';

/** «2026-12». */
export type MonthKey = string;

export const MONTH_NAMES = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];
export const WEEKDAYS = ['L', 'M', 'M', 'J', 'V', 'S', 'D'];
export const WEEKDAY_NAMES = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];

export const isMonthKey = (v: unknown): v is MonthKey => typeof v === 'string' && /^\d{4}-(0[1-9]|1[0-2])$/.test(v);
export const monthOf = (day: DayKey): MonthKey => day.slice(0, 7);
export const monthLabel = (m: MonthKey) => `${MONTH_NAMES[Number(m.slice(5, 7)) - 1]} ${m.slice(0, 4)}`;

export function shiftMonth(m: MonthKey, n: number): MonthKey {
  const y = Number(m.slice(0, 4));
  const i = Number(m.slice(5, 7)) - 1 + n;
  const yy = y + Math.floor(i / 12);
  const mm = ((i % 12) + 12) % 12;
  return `${yy}-${String(mm + 1).padStart(2, '0')}`;
}

export const daysInMonth = (m: MonthKey) => new Date(Number(m.slice(0, 4)), Number(m.slice(5, 7)), 0).getDate();

export interface MonthCell {
  day: DayKey;
  inMonth: boolean;
  state: CellState;
  km: number;
  runs: number;
  /** peso cargado ese día */
  kg: number | null;
}

export interface MonthStats {
  ok: number;
  fail: number;
  /** cumplidos / juzgados (null sin días juzgados) */
  rate: number | null;
  km: number;
  runs: number;
  weighs: number;
  /** cambio de peso en el mes: último pesaje del mes contra el último anterior (o el primero del mes) */
  kgDelta: number | null;
}

export interface MonthView {
  month: MonthKey;
  weeks: MonthCell[][];
  stats: MonthStats;
}

interface RunLike {
  date: DayKey;
  distanceM: number;
}
interface WeighLike {
  date: DayKey;
  kg: number;
}

export function monthView(month: MonthKey, i: { ledger: Readonly<Record<DayKey, DayVerdict>>; today: DayKey; start: DayKey; runs: readonly RunLike[]; weights: readonly WeighLike[] }): MonthView {
  const first = `${month}-01`;
  const last = `${month}-${String(daysInMonth(month)).padStart(2, '0')}`;
  const weeks: MonthCell[][] = [];
  const stats: MonthStats = { ok: 0, fail: 0, rate: null, km: 0, runs: 0, weighs: 0, kgDelta: null };
  for (let d = weekStart(first); d <= last; ) {
    const row: MonthCell[] = [];
    for (let k = 0; k < 7; k++, d = addDays(d, 1)) {
      const inMonth = d >= first && d <= last;
      const rs = onDate(i.runs, d);
      const km = rs.reduce((a, r) => a + r.distanceM, 0) / 1000;
      const w = onDate(i.weights, d).at(-1) ?? null;
      const state = cellState(i.ledger[d], d, i.today, i.start);
      row.push({ day: d, inMonth, state, km, runs: rs.length, kg: w?.kg ?? null });
      if (!inMonth || d > i.today) continue;
      if (state === 'ok' || state === 'ok-hi') stats.ok++;
      if (state === 'fail' || state === 'fail-hi') stats.fail++;
      stats.km += km;
      stats.runs += rs.length;
      if (w) stats.weighs++;
    }
    weeks.push(row);
  }
  const judged = stats.ok + stats.fail;
  stats.rate = judged ? stats.ok / judged : null;
  stats.km = Math.round(stats.km * 10) / 10;
  const end = lastOnOrBefore(i.weights, last < i.today ? last : i.today);
  const before = lastOnOrBefore(i.weights, addDays(first, -1));
  const firstIn = i.weights.find((w) => w.date >= first && w.date <= last);
  const base = before ?? firstIn;
  if (end && end.date >= first && base && base !== end) stats.kgDelta = Math.round((end.kg - base.kg) * 10) / 10;
  return { month, weeks, stats };
}
