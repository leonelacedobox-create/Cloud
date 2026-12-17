import { kmTarget } from '@/core/challenges/challenges';
import type { RunRecord } from '@/core/run/record';
import { addDays, weekStart, type DayKey } from '@/core/time/dates';

export interface WeekBar {
  ws: DayKey;
  km: number;
  runs: number;
  kcal: number;
  /** meta del desafío de km de esa semana */
  target: number;
  /** semana en curso (incompleta) */
  current: boolean;
  met: boolean;
}

export interface WeeklyVolume {
  weeks: WeekBar[];
  /** promedio de las semanas completas mostradas */
  avgKm: number;
  yMax: number;
}

/** Km por semana (lunes–domingo) de las últimas `n` semanas desde el inicio de la misión. */
export function weeklyVolume(runs: readonly RunRecord[], today: DayKey, since: DayKey, n = 12): WeeklyVolume {
  const byWeek = new Map<DayKey, { km: number; runs: number; kcal: number }>();
  for (const r of runs) {
    const ws = weekStart(r.date);
    const w = byWeek.get(ws) ?? { km: 0, runs: 0, kcal: 0 };
    w.km += r.distanceM / 1000;
    w.runs++;
    w.kcal += r.kcal;
    byWeek.set(ws, w);
  }
  const kmOf = (ws: DayKey) => byWeek.get(ws)?.km ?? 0;
  const cur = weekStart(today);
  const first = weekStart(since);
  const start = addDays(cur, -7 * (n - 1));
  const from = first > start ? first : start;

  const weeks: WeekBar[] = [];
  for (let ws = from; ws <= cur; ws = addDays(ws, 7)) {
    const prev4 = [1, 2, 3, 4].reduce((s, k) => s + kmOf(addDays(ws, -7 * k)), 0) / 4;
    const w = byWeek.get(ws) ?? { km: 0, runs: 0, kcal: 0 };
    const km = Math.round(w.km * 100) / 100;
    const target = kmTarget(prev4);
    weeks.push({ ws, km, runs: w.runs, kcal: Math.round(w.kcal), target, current: ws === cur, met: km >= target });
  }
  const done = weeks.filter((w) => !w.current);
  const avgKm = done.length ? done.reduce((s, w) => s + w.km, 0) / done.length : 0;
  const top = Math.max(10, ...weeks.map((w) => Math.max(w.km, w.target)));
  return { weeks, avgKm, yMax: Math.ceil((top * 1.15) / 5) * 5 };
}
