import { daysBetween, type DayKey } from '@/core/time/dates';

export type ChallengeKind = 'km' | 'deficitDays' | 'waterDays' | 'pushups' | 'weighins' | 'longRun' | 'strengthDays' | 'cleanDays';

export interface Challenge {
  kind: ChallengeKind;
  target: number;
  title: string;
  unit: string;
}

/** Datos de una semana (lunes→domingo) hasta hoy. */
export interface WeekStats {
  km: number;
  deficitDays: number;
  waterDays: number;
  pushups: number;
  weighins: number;
  longestRunKm: number;
  strengthDays: number;
  cleanDays: number;
}

/** Historial previo a la semana (estable durante toda la semana). */
export interface ChallengeHistory {
  avgWeeklyKm: number; // promedio de las 4 semanas anteriores
  longestRunKm: number; // carrera más larga de las 4 semanas anteriores
}

const OPTIONAL: readonly ChallengeKind[] = ['deficitDays', 'waterDays', 'pushups', 'weighins', 'longRun', 'strengthDays', 'cleanDays'];

/** Hash determinístico simple (FNV-1a) para elegir desafíos por semana. */
export function hash(s: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < s.length; i++) {
    h ^= s.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

/** Meta semanal de km: +15 % sobre el promedio de las 4 semanas previas, mínimo 10. */
export const kmTarget = (avgWeeklyKm: number): number => Math.max(10, Math.round(avgWeeklyKm * 1.15));

function make(kind: ChallengeKind, h: ChallengeHistory): Challenge {
  switch (kind) {
    case 'km': {
      const t = kmTarget(h.avgWeeklyKm);
      return { kind, target: t, title: `Correr ${t} km en la semana`, unit: 'km' };
    }
    case 'deficitDays':
      return { kind, target: 5, title: '5 días con déficit cumplido', unit: 'días' };
    case 'waterDays':
      return { kind, target: 5, title: '5 días con agua completa', unit: 'días' };
    case 'pushups':
      return { kind, target: 300, title: '300 flexiones en la semana', unit: 'reps' };
    case 'weighins':
      return { kind, target: 4, title: 'Pesarte 4 veces', unit: 'pesajes' };
    case 'longRun': {
      const t = Math.min(21, Math.max(5, Math.ceil(h.longestRunKm) + 1));
      return { kind, target: t, title: `Una carrera de ${t} km`, unit: 'km' };
    }
    case 'strengthDays':
      return { kind, target: 3, title: '3 días de fuerza (≥100 eq)', unit: 'días' };
    case 'cleanDays':
      return { kind, target: 3, title: '3 días limpios (checklist 4/4)', unit: 'días' };
  }
}

/** 3 desafíos por semana: siempre km + 2 elegidos por la semana. */
export function weekChallenges(weekStart: DayKey, h: ChallengeHistory): Challenge[] {
  const seed = hash(weekStart);
  const a = seed % OPTIONAL.length;
  let b = Math.floor(seed / OPTIONAL.length) % (OPTIONAL.length - 1);
  if (b >= a) b++;
  return [make('km', h), make(OPTIONAL[a]!, h), make(OPTIONAL[b]!, h)];
}

export function valueOf(kind: ChallengeKind, s: WeekStats): number {
  return kind === 'longRun' ? s.longestRunKm : s[kind];
}

export interface ChallengeProgress extends Challenge {
  value: number;
  done: boolean;
  frac: number;
}

export function progressOf(list: readonly Challenge[], s: WeekStats): ChallengeProgress[] {
  return list.map((c) => {
    const value = valueOf(c.kind, s);
    return { ...c, value, done: value >= c.target, frac: Math.min(1, value / c.target) };
  });
}

/** Días restantes en la semana contando hoy (lunes = 7, domingo = 1). */
export const daysLeftInWeek = (weekStart: DayKey, today: DayKey) => Math.max(0, 7 - daysBetween(weekStart, today));
