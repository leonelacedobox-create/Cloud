import { addDays, daysBetween, weekStart, type DayKey } from '@/core/time/dates';
import type { DayVerdict } from './verdict';

/** Estado visual de una celda. */
export type CellState = 'none' | 'ok' | 'ok-hi' | 'fail' | 'fail-hi' | 'today' | 'future';

export interface HeatCell {
  day: DayKey;
  state: CellState;
  verdict: DayVerdict | null;
}

export interface Heatmap {
  weeks: HeatCell[][]; // columnas lunes→domingo
  months: { col: number; label: string }[];
  stats: { ok: number; fail: number; rate: number | null };
}

/** Día cumplido con ≥5 km corridos = verde intenso. Fallo con ≥2 motivos = rojo intenso. */
export const HI_KM = 5;

const MONTHS = ['ENE', 'FEB', 'MAR', 'ABR', 'MAY', 'JUN', 'JUL', 'AGO', 'SEP', 'OCT', 'NOV', 'DIC'];

export function cellState(v: DayVerdict | undefined, day: DayKey, today: DayKey, start: DayKey): CellState {
  if (day > today) return 'future';
  if (day === today) return 'today';
  if (day < start || !v || v.status === 'void') return 'none';
  if (v.status === 'ok') return v.kmRun >= HI_KM ? 'ok-hi' : 'ok';
  return v.reasons.length >= 2 ? 'fail-hi' : 'fail';
}

/** Calendario tipo contribuciones: `weeks` columnas terminando en la semana de hoy. */
export function heatmap(ledger: Readonly<Record<DayKey, DayVerdict>>, today: DayKey, start: DayKey, weeks = 16): Heatmap {
  const first = addDays(weekStart(today), -7 * (weeks - 1));
  const cols: HeatCell[][] = [];
  const months: Heatmap['months'] = [];
  let ok = 0;
  let fail = 0;
  let lastMonth = -1;
  for (let w = 0; w < weeks; w++) {
    const col: HeatCell[] = [];
    for (let d = 0; d < 7; d++) {
      const day = addDays(first, w * 7 + d);
      const v = ledger[day];
      const state = cellState(v, day, today, start);
      if (state === 'ok' || state === 'ok-hi') ok++;
      if (state === 'fail' || state === 'fail-hi') fail++;
      col.push({ day, state, verdict: day < today && day >= start ? (v ?? null) : null });
    }
    const m = Number(col[0]!.day.slice(5, 7)) - 1;
    if (m !== lastMonth) {
      // Sin lugar (<2 columnas) la etiqueta nueva reemplaza a la anterior (mes parcial).
      const prev = months[months.length - 1];
      if (prev && w - prev.col < 2) months[months.length - 1] = { col: w, label: MONTHS[m]! };
      else months.push({ col: w, label: MONTHS[m]! });
      lastMonth = m;
    }
    cols.push(col);
  }
  return { weeks: cols, months, stats: { ok, fail, rate: ok + fail ? ok / (ok + fail) : null } };
}

/** Días de misión transcurridos (para contexto). */
export const missionDays = (start: DayKey, today: DayKey) => Math.max(0, daysBetween(start, today));
