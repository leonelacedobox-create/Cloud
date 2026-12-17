/** Distancia al objetivo: cuánto falta en kg y en lo que cuesta recorrerlo (kcal, km, gramos por día, semanas). */
import { daysBetween, type DayKey } from '@/core/time/dates';
import { kmToBurn } from './messages';

const KCAL_PER_KG = 7700;
/** Con el último pesaje más viejo que esto, la distancia puede estar desactualizada. */
export const STALE_WEIGH_DAYS = 4;

export interface DistanceInput {
  startKg: number;
  currentKg: number;
  targetKg: number;
  today: DayKey;
  deadline: DayKey;
  /** peso de hace 7 días (último pesaje en o antes), null si no hay */
  weekAgoKg: number | null;
  /** día del último pesaje (null = nunca se pesó) */
  lastWeighDay: DayKey | null;
  /** hitos cada N kg */
  step: number;
}

export interface DistanceTick {
  kg: number;
  /** posición en la regla, 0 = inicio, 1 = meta */
  pos: number;
  passed: boolean;
}

export interface GoalDistance {
  leftKg: number;
  lostKg: number;
  totalKg: number;
  /** recorrido (0..1); negativo no: si subió queda en 0 */
  pct: number;
  /** posición actual en la regla (puede ser < 0 si está por encima del inicio) */
  pos: number;
  done: boolean;
  /** por encima del peso inicial */
  gained: boolean;
  kcal: number;
  km: number;
  /** salidas de 5 km */
  runs5k: number;
  daysLeft: number;
  /** gramos por día que hacen falta hasta el límite (null si no quedan días) */
  gPerDay: number | null;
  /** cambio de los últimos 7 días (negativo = bajó) */
  weekKg: number | null;
  /** semanas hasta la meta al ritmo de esta semana (null si no bajó) */
  weeksAtPace: number | null;
  /** días desde el último pesaje cuando ya es viejo (null = al día) */
  staleDays: number | null;
  ticks: DistanceTick[];
}

const r1 = (v: number) => Math.round(v * 10) / 10;

export function goalDistance(i: DistanceInput): GoalDistance {
  const totalKg = Math.max(0.1, i.startKg - i.targetKg);
  const leftKg = Math.max(0, r1(i.currentKg - i.targetKg));
  const lostKg = r1(i.startKg - i.currentKg);
  const pos = (i.startKg - i.currentKg) / totalKg;
  const done = i.currentKg <= i.targetKg;
  const km = Math.round(kmToBurn(leftKg, i.currentKg));
  const daysLeft = Math.max(0, daysBetween(i.today, i.deadline));
  const weekKg = i.weekAgoKg === null ? null : r1(i.currentKg - i.weekAgoKg);
  const since = i.lastWeighDay === null ? null : daysBetween(i.lastWeighDay, i.today);
  const ticks: DistanceTick[] = [];
  // tope de marcas: con datos reales son ≤ 160; un perfil dañado (1e9 kg) creaba mil millones y tiraba la pestaña
  for (let k = 1; i.step > 0 && k * i.step < totalKg - 1e-9 && k <= 250; k++) {
    const kg = r1(i.startKg - k * i.step);
    ticks.push({ kg, pos: (k * i.step) / totalKg, passed: i.currentKg <= kg });
  }
  return {
    leftKg,
    lostKg,
    totalKg: r1(totalKg),
    pct: Math.min(1, Math.max(0, pos)),
    pos,
    done,
    gained: i.currentKg > i.startKg,
    kcal: Math.round(leftKg * KCAL_PER_KG),
    km,
    runs5k: Math.ceil(km / 5),
    daysLeft,
    gPerDay: done || daysLeft <= 0 ? null : Math.round((leftKg * 1000) / daysLeft),
    weekKg,
    weeksAtPace: !done && weekKg !== null && weekKg < -0.05 ? Math.ceil(leftKg / -weekKg) : null,
    staleDays: since === null ? null : since >= STALE_WEIGH_DAYS ? since : null,
    ticks,
  };
}
