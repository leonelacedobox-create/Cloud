export interface IntervalCfg {
  workS: number;
  restS: number;
  rounds: number;
}

export const INTERVAL_PRESETS: { label: string; cfg: IntervalCfg }[] = [
  { label: '1′ / 1′ ×8', cfg: { workS: 60, restS: 60, rounds: 8 } },
  { label: '30″ / 30″ ×10', cfg: { workS: 30, restS: 30, rounds: 10 } },
  { label: '2′ / 1′ ×6', cfg: { workS: 120, restS: 60, rounds: 6 } },
  { label: 'Tabata 20″/10″ ×8', cfg: { workS: 20, restS: 10, rounds: 8 } },
];

export type Phase = 'work' | 'rest' | 'done';

export interface PhaseState {
  phase: Phase;
  round: number; // 1..rounds
  remainingMs: number; // de la fase actual
  phaseMs: number; // duración total de la fase actual
}

export const intervalTotalMs = (c: IntervalCfg) => c.rounds * (c.workS + c.restS) * 1000 - c.restS * 1000;

/** Fase en función del tiempo activo (las pausas congelan el reloj). Sin descanso tras la última ronda. */
export function intervalPhase(c: IntervalCfg, elapsedMs: number): PhaseState {
  const cycle = (c.workS + c.restS) * 1000;
  const total = intervalTotalMs(c);
  if (elapsedMs >= total) return { phase: 'done', round: c.rounds, remainingMs: 0, phaseMs: 0 };
  const round = Math.floor(elapsedMs / cycle) + 1;
  const inCycle = elapsedMs - (round - 1) * cycle;
  if (inCycle < c.workS * 1000) return { phase: 'work', round, remainingMs: c.workS * 1000 - inCycle, phaseMs: c.workS * 1000 };
  return { phase: 'rest', round, remainingMs: cycle - inCycle, phaseMs: c.restS * 1000 };
}

export function isIntervalCfg(v: unknown): v is IntervalCfg {
  const c = v as Partial<IntervalCfg> | null;
  const ok = (n: unknown, min: number, max: number) => typeof n === 'number' && Number.isInteger(n) && n >= min && n <= max;
  return !!c && ok(c.workS, 5, 1800) && ok(c.restS, 0, 1800) && ok(c.rounds, 1, 50);
}
