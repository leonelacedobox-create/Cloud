import { useMemo } from 'react';
import { STORAGE_KEYS } from '@/config/app';
import type { RunRecord } from '@/core/run/record';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { strengthDay, type StrengthSet } from '@/core/strength/strength';
import { activeRestCredit } from '@/core/training/activeRest';
import { loadSeries, loadStatus } from '@/core/training/load';
import { buildWeekPlan, parseWeekPlan, planStatus, reschedule, type DayDone, type PlanStatus, type Reschedule, type WeekPlan } from '@/core/training/weekPlan';
import type { Workout } from '@/core/training/workout';
import { addDays, dayKey, weekStart, type DayKey } from '@/core/time/dates';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { workoutsStore } from './workouts';
import { daysStore, intensityOf, type DaysState } from './days';
import { INTENSITY, scaleKm, type Intensity } from '@/core/training/intensity';

/** Envuelto en un objeto: un store que puede valer null no pasaría la validación del respaldo. */
export interface PlanState {
  cur: WeekPlan | null;
}
export const planStore = createPersistedStore<PlanState>({
  key: STORAGE_KEYS.plan,
  version: 1,
  initial: { cur: null },
  parse: (d) => (typeof d === 'object' && d !== null && !Array.isArray(d) ? { cur: parseWeekPlan((d as { cur?: unknown }).cur) } : null),
});

interface Src {
  runs: readonly RunRecord[];
  strength: readonly StrengthSet[];
  workouts: readonly Workout[];
}

const srcNow = (): Src => ({ runs: runsStore.get(), strength: strengthStore.get(), workouts: workoutsStore.get() });

/** Base del plan: las 4 semanas anteriores a la semana del plan. */
export function planInputs(week: DayKey, s: Src) {
  const from = addDays(week, -28);
  const runs = s.runs.filter((r) => r.date >= from && r.date < week);
  const km = runs.reduce((a, r) => a + r.distanceM, 0) / 1000;
  const n = runs.filter((r) => r.distanceM >= 1000).length;
  const level = loadStatus(loadSeries(s, addDays(week, -1))).level;
  return { avgWeeklyKm: km / 4, runsPerWeek: n / 4, level };
}

/** Arma el plan de la semana si no hay uno para esta semana (una vez por semana, al abrir). */
export function ensureWeekPlan(today: DayKey = dayKey(), now = Date.now()): WeekPlan {
  const week = weekStart(today);
  const cur = planStore.get().cur;
  if (cur && cur.week === week) return cur;
  const p = buildWeekPlan({ week, ...planInputs(week, srcNow()), now });
  planStore.set({ cur: p });
  return p;
}

/** Rehace el plan de la semana con los datos de hoy (lo hecho sigue contando: se juzga contra los registros). */
export function rebuildWeekPlan(today: DayKey = dayKey(), now = Date.now()): WeekPlan {
  const week = weekStart(today);
  const p = buildWeekPlan({ week, ...planInputs(week, srcNow()), now });
  planStore.set({ cur: p });
  return p;
}

export function dayDone(day: DayKey, s: Src): DayDone {
  let km = 0;
  for (const r of s.runs) if (r.date === day) km += r.distanceM / 1000;
  let hiitS = 0;
  for (const w of s.workouts) if (w.date === day && (w.kind === 'hiit' || w.kind === 'express' || w.kind === 'test')) hiitS += w.totalS;
  return { km, strength: strengthDay(s.strength, day).valid, hiitMin: hiitS / 60, activeRest: activeRestCredit(s.workouts, day) };
}

/** Días de la semana con algo registrado: no se pisan al reprogramar. */
export function doneDays(plan: WeekPlan, today: DayKey, s: Src = srcNow(), days: DaysState = daysStore.get()): Set<DayKey> {
  const created = dayKey(new Date(plan.createdAt));
  const out = new Set<DayKey>();
  for (const p of plan.days) {
    const st = planStatus(p, dayDone(p.day, s), today, created, INTENSITY[intensityOf(days, p.day)].factor);
    if (st === 'done' || st === 'partial' || st === 'swapped') out.add(p.day);
  }
  return out;
}

/** Mueve un día fallado al lugar que quede y guarda el plan. */
export function rescheduleMissed(day: DayKey, today: DayKey = dayKey()): Reschedule {
  const cur = planStore.get().cur;
  if (!cur || cur.week !== weekStart(today)) return { ok: false, reason: 'No hay plan para esta semana.' };
  const r = reschedule(cur, day, today, doneDays(cur, today));
  if (r.ok) planStore.set({ cur: r.plan });
  return r;
}

export interface PlanView {
  plan: WeekPlan;
  rows: { p: WeekPlan['days'][number]; done: DayDone; status: PlanStatus; movable: boolean; intensity: Intensity; km?: number }[];
  doneN: number;
  kmDone: number;
  kmPlan: number;
}

export function usePlanView(today: DayKey = dayKey()): PlanView | null {
  const plan = useStore(planStore).cur;
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const workouts = useStore(workoutsStore);
  const days = useStore(daysStore);
  return useMemo(() => {
    if (!plan || plan.week !== weekStart(today)) return null;
    const s = { runs, strength, workouts };
    const created = dayKey(new Date(plan.createdAt));
    const base = plan.days.map((p) => {
      const done = dayDone(p.day, s);
      const intensity = intensityOf(days, p.day);
      return { p, done, intensity, ...(p.km !== undefined ? { km: scaleKm(p.km, intensity) } : {}), status: planStatus(p, done, today, created, INTENSITY[intensity].factor) };
    });
    const busy = new Set(base.filter((r) => r.status === 'done' || r.status === 'partial' || r.status === 'swapped').map((r) => r.p.day));
    const rows = base.map((r) => ({ ...r, movable: r.status === 'missed' && reschedule(plan, r.p.day, today, busy).ok }));
    const kmDone = rows.reduce((a, r) => a + r.done.km, 0);
    // lo movido no cuenta doble: vale donde quedó
    const kmPlan = rows.reduce((a, r) => a + (r.p.movedTo ? 0 : (r.km ?? 0)), 0);
    return { plan, rows, doneN: rows.filter((r) => r.status === 'done').length, kmDone, kmPlan };
  }, [plan, runs, strength, workouts, days, today]);
}
