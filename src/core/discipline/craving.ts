/** Protocolo anti-antojo: el impulso cae en ~5 minutos si no se alimenta. */
export const CRAVING_MS = 5 * 60_000;
/** Antojo típico (porción de algo dulce/frito) para calcular el costo. */
export const CRAVING_KCAL = 500;
/** Ritmo de referencia para traducir kcal a minutos de carrera. */
export const REF_PACE_S = 360;

export type CravingOutcome = 'resisted' | 'gave';

export interface CravingLog {
  ts: number;
  outcome: CravingOutcome;
}

export interface CravingState {
  active: number | null; // ts de inicio del protocolo en curso
  log: CravingLog[];
}

export const WARNINGS = [
  'El antojo dura 5 minutos. El peso, meses.',
  'No tenés hambre. Tenés aburrimiento.',
  'Cada bocado de esto lo pagás corriendo.',
  'El que eras quiere volver. No lo dejes.',
  'Nadie te obliga. Por eso no hay excusa.',
  'Comer ahora es elegir perder.',
  'Esto no es una recompensa. Es un retroceso.',
  'Aguantá. Ganás vos o gana el antojo.',
  'Disciplina es hacer lo que dijiste cuando ya no tenés ganas.',
  'Tomá agua. Respirá. Esperá. Es solo química.',
] as const;

/** Frase vigente: rota cada 30 s desde el inicio. */
export const warningAt = (elapsedMs: number, seed = 0, pool: readonly string[] = WARNINGS) => pool[(Math.floor(elapsedMs / 30_000) + seed) % pool.length]!;

/** Costo de ceder: km y minutos de carrera para quemar `kcal`. */
export function cravingCost(kcal: number, kg: number) {
  const km = kcal / (kg * 1.036);
  return { km, minutes: (km * REF_PACE_S) / 60 };
}

export function cravingStats(log: readonly CravingLog[]) {
  const resisted = log.filter((l) => l.outcome === 'resisted').length;
  const gave = log.length - resisted;
  // Racha de resistencias consecutivas (desde la más reciente).
  let streak = 0;
  for (let i = log.length - 1; i >= 0 && log[i]!.outcome === 'resisted'; i--) streak++;
  return { resisted, gave, streak, rate: log.length ? resisted / log.length : null };
}

export function parseCravings(d: unknown): CravingState | null {
  if (typeof d !== 'object' || d === null) return null;
  const r = d as Partial<CravingState>;
  const log = Array.isArray(r.log)
    ? r.log.filter((l): l is CravingLog => !!l && typeof l.ts === 'number' && (l.outcome === 'resisted' || l.outcome === 'gave'))
    : [];
  return { active: typeof r.active === 'number' ? r.active : null, log };
}
