import { kmTarget } from '@/core/challenges/challenges';
import { addDays, isDayKey, weekStart, type DayKey } from '@/core/time/dates';
import type { LoadLevel } from './load';

/** Lo que toca cada día. La semana va de lunes a domingo. */
export type PlanKind = 'run' | 'long' | 'strength' | 'hiit' | 'activeRest';
export const PLAN_KINDS: readonly PlanKind[] = ['run', 'long', 'strength', 'hiit', 'activeRest'];

export const PLAN_LABEL: Record<PlanKind, string> = {
  run: 'Carrera',
  long: 'Fondo',
  strength: 'Fuerza',
  hiit: 'HIIT',
  activeRest: 'Descanso activo',
};

export interface PlanDay {
  day: DayKey;
  kind: PlanKind;
  /** km objetivo (carreras) */
  km?: number;
  /** de dónde vino si se reprogramó */
  movedFrom?: DayKey;
  /** a dónde se fue (día fallado que se reprogramó) */
  movedTo?: DayKey;
}

export interface PlanBasis {
  avgWeeklyKm: number;
  runsPerWeek: number;
  level: LoadLevel;
  targetKm: number;
}

export interface WeekPlan {
  week: DayKey;
  days: PlanDay[];
  createdAt: number;
  basis: PlanBasis;
}

/** Plantillas por cantidad de días de carrera (índice 0 = lunes). Siempre un descanso activo: no es opcional. */
const TEMPLATES: Record<2 | 3 | 4 | 5, PlanKind[]> = {
  2: ['strength', 'run', 'activeRest', 'strength', 'hiit', 'strength', 'long'],
  3: ['strength', 'run', 'activeRest', 'run', 'strength', 'hiit', 'long'],
  4: ['strength', 'run', 'activeRest', 'run', 'strength', 'run', 'long'],
  5: ['run', 'run', 'activeRest', 'run', 'strength', 'run', 'long'],
};

const half = (v: number) => Math.round(v * 2) / 2;

/**
 * Arma la semana con lo que viene haciendo: km = meta del desafío (promedio de 4 semanas + 15 %), días de carrera
 * según su costumbre. Con sobrecarga baja (descarga: −10 % y un día menos de carrera); aflojando, suma un día.
 */
export function buildWeekPlan(o: { week: DayKey; avgWeeklyKm: number; runsPerWeek: number; level: LoadLevel; now: number }): WeekPlan {
  const deload = o.level === 'overload';
  const targetKm = deload ? Math.max(8, Math.round(o.avgWeeklyKm * 0.9)) : o.level === 'caution' ? Math.max(10, Math.round(o.avgWeeklyKm)) : kmTarget(o.avgWeeklyKm);
  const base = Math.round(o.runsPerWeek) + (o.level === 'low' ? 1 : 0) - (deload ? 1 : 0);
  const runDays = Math.max(deload ? 2 : 3, Math.min(5, base)) as 2 | 3 | 4 | 5;
  const tpl = TEMPLATES[runDays];
  const longKm = Math.max(5, half(targetKm * 0.35));
  const easy = runDays - 1;
  const eachKm = Math.max(3, half((targetKm - longKm) / Math.max(1, easy)));
  const week = weekStart(o.week);
  const days = tpl.map((kind, i): PlanDay => {
    const day = addDays(week, i);
    return kind === 'run' ? { day, kind, km: eachKm } : kind === 'long' ? { day, kind, km: longKm } : { day, kind };
  });
  return { week, days, createdAt: o.now, basis: { avgWeeklyKm: Math.round(o.avgWeeklyKm * 10) / 10, runsPerWeek: Math.round(o.runsPerWeek * 10) / 10, level: o.level, targetKm } };
}

export const planKm = (p: WeekPlan) => p.days.reduce((a, d) => a + (d.km ?? 0), 0);

/** Lo hecho un día, para juzgar el plan. */
export interface DayDone {
  km: number;
  strength: boolean;
  /** minutos de rutina/HIIT/prueba */
  hiitMin: number;
  activeRest: boolean;
}

/** `before`: día anterior a que existiera el plan (no se juzga como fallado lo que nunca se pidió). */
export type PlanStatus = 'done' | 'partial' | 'swapped' | 'missed' | 'moved' | 'before' | 'today' | 'upcoming';

/** Un día cumple lo suyo; si hizo otra cosa que también cuenta, es «cambiado» (no se pierde, pero no es el plan). */
/** `factor`: intensidad del día (0,7 suave · 1 · 1,25 asalto) sobre los km del plan. */
export function planStatus(p: PlanDay, done: DayDone, today: DayKey, createdDay: DayKey = p.day, factor = 1): PlanStatus {
  const ok =
    p.kind === 'run' || p.kind === 'long'
      ? done.km >= (p.km ?? 0) * factor * (p.kind === 'long' ? 0.9 : 0.8)
      : p.kind === 'strength'
        ? done.strength
        : p.kind === 'hiit'
          ? done.hiitMin >= 10
          : done.activeRest || done.km >= 1 || done.strength || done.hiitMin >= 10;
  if (ok) return 'done';
  if ((p.kind === 'run' || p.kind === 'long') && done.km > 0) return 'partial';
  const other = done.km >= 1 || done.strength || done.hiitMin >= 10;
  if (other) return 'swapped';
  if (p.day < today) return p.movedTo ? 'moved' : p.day < createdDay ? 'before' : 'missed';
  return p.day === today ? 'today' : 'upcoming';
}

export function parseWeekPlan(v: unknown): WeekPlan | null {
  const p = v as Partial<WeekPlan> | null;
  if (!p || !isDayKey(p.week) || !Array.isArray(p.days) || p.days.length !== 7 || typeof p.createdAt !== 'number' || !p.basis) return null;
  const days: PlanDay[] = [];
  for (const d of p.days) {
    if (!d || !isDayKey(d.day) || !PLAN_KINDS.includes(d.kind)) return null;
    days.push({
      day: d.day,
      kind: d.kind,
      ...(typeof d.km === 'number' && d.km > 0 && d.km < 100 ? { km: d.km } : {}),
      ...(isDayKey(d.movedFrom) ? { movedFrom: d.movedFrom } : {}),
      ...(isDayKey(d.movedTo) ? { movedTo: d.movedTo } : {}),
    });
  }
  return { week: p.week, days, createdAt: p.createdAt, basis: p.basis as PlanBasis };
}

/** Qué tan importante es cada sesión: al reprogramar, lo fallado pisa lo menos importante que quede. */
export const PRIORITY: Record<PlanKind, number> = { long: 5, run: 4, strength: 3, hiit: 2, activeRest: 1 };
/** Lo que se posterga se paga con interés: +10 % de km. */
export const INTEREST = 1.1;

export type Reschedule =
  | { ok: true; plan: WeekPlan; to: DayKey; replaced: PlanKind; km?: number }
  | { ok: true; plan: WeekPlan; to: DayKey; folded: true; km: number }
  | { ok: false; reason: string };

/**
 * Mueve una sesión fallada al día que queda (hoy o después, sin hacer) con la sesión menos importante.
 * Si no hay lugar y era una carrera, la mitad de sus km se suman al fondo. Cada día fallado se mueve una vez.
 */
export function reschedule(plan: WeekPlan, missedDay: DayKey, today: DayKey, doneDays: ReadonlySet<DayKey>): Reschedule {
  const src = plan.days.find((d) => d.day === missedDay);
  if (!src || src.day >= today) return { ok: false, reason: 'Sólo se reprograma un día ya pasado.' };
  if (src.movedTo) return { ok: false, reason: 'Ese día ya se reprogramó.' };
  const km = src.km !== undefined ? half(src.km * INTEREST) : undefined;
  const cands = plan.days.filter((d) => d.day >= today && !doneDays.has(d.day) && !d.movedFrom && PRIORITY[d.kind] < PRIORITY[src.kind]);
  cands.sort((a, b) => PRIORITY[a.kind] - PRIORITY[b.kind] || a.day.localeCompare(b.day));
  const to = cands[0];
  if (to) {
    const days = plan.days.map((d) =>
      d.day === src.day ? { ...d, movedTo: to.day } : d.day === to.day ? { day: to.day, kind: src.kind, ...(km !== undefined ? { km } : {}), movedFrom: src.day } : d,
    );
    return { ok: true, plan: { ...plan, days }, to: to.day, replaced: to.kind, ...(km !== undefined ? { km } : {}) };
  }
  const long = plan.days.find((d) => d.kind === 'long' && d.day >= today && !doneDays.has(d.day));
  if (src.km !== undefined && long && long.day !== src.day) {
    const add = half(src.km * 0.5);
    const days = plan.days.map((d) => (d.day === src.day ? { ...d, movedTo: long.day } : d.day === long.day ? { ...d, km: half((d.km ?? 0) + add) } : d));
    return { ok: true, plan: { ...plan, days }, to: long.day, folded: true, km: add };
  }
  return { ok: false, reason: 'No queda lugar esta semana: se pierde. La próxima, sin fallar.' };
}
