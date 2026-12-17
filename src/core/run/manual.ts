import { endOfDay, type DayKey } from '@/core/time/dates';
import { runningKcal } from './calories';
import type { RunRecord } from './record';

export interface ManualInput {
  date: DayKey;
  distanceKm: number;
  durationMs: number;
  kind: 'cinta' | 'exterior';
  note?: string;
}

/** Ritmo plausible para un humano: entre 2:30 y 20:00 min/km. */
export function validateManual(i: Partial<ManualInput>): string | null {
  if (!i.distanceKm || i.distanceKm < 0.1 || i.distanceKm > 100) return 'Distancia entre 0.1 y 100 km.';
  if (!i.durationMs || i.durationMs < 60_000) return 'Duración inválida.';
  const pace = i.durationMs / 1000 / i.distanceKm;
  if (pace < 150) return 'Ritmo imposible (< 2:30/km). No te mientas.';
  if (pace > 1200) return 'Más de 20 min/km es caminar parado.';
  return null;
}

/** Registro manual: sin ruta; parciales estimados a ritmo constante. */
export function buildManualRecord(i: ManualInput, kg: number, id: string, now = Date.now()): RunRecord {
  const end = Math.min(endOfDay(i.date).getTime(), now);
  const pace = i.durationMs / i.distanceKm; // ms/km
  const fullKm = Math.floor(i.distanceKm);
  return {
    id,
    date: i.date,
    startedAt: end - i.durationMs,
    endedAt: end,
    durationMs: i.durationMs,
    distanceM: i.distanceKm * 1000,
    kcal: runningKcal(kg, i.distanceKm),
    avgPaceS: pace / 1000,
    maxSpeedMs: 0,
    splitsMs: Array.from({ length: fullKm }, () => Math.round(pace)),
    best1kMs: i.distanceKm >= 1 ? Math.round(pace) : null,
    best5kMs: i.distanceKm >= 5 ? Math.round(pace * 5) : null,
    route: [],
    source: 'manual',
    kg,
    goal: null,
    targetPaceS: null,
    intervals: null,
    note: [i.kind === 'cinta' ? 'Cinta' : 'Exterior sin GPS', i.note].filter(Boolean).join(' · '),
  };
}
