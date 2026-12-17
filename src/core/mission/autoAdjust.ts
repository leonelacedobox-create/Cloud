/** Días hacia atrás que se miran para la deuda calórica. */
export const ADJUST_WINDOW = 7;
/** Tope de recorte diario por deuda: más que esto no se sostiene. */
export const ADJUST_MAX = 300;

/**
 * Recorte del límite por deuda acumulada: el exceso neto de la última semana (kcal comidas de más contra el
 * límite base y lo entrenado; los días con margen descuentan) se devuelve en 7 días. Nunca suma calorías.
 */
export function debtAdjust(excesses: readonly number[]): number {
  const net = excesses.reduce((s, x) => s + x, 0);
  if (net <= 0) return 0;
  return Math.min(ADJUST_MAX, Math.round(net / ADJUST_WINDOW));
}

export interface LimitBreakdown {
  /** límite por peso actual y plan (Mifflin + déficit del plan) */
  base: number;
  /** recorte por deuda */
  adjust: number;
  /** recorte del escudo de fin de semana */
  shield: number;
  /** piso de seguridad */
  floor: number;
  /** límite final del día */
  limit: number;
  /** el piso frenó parte del recorte */
  floored: boolean;
}

/** Arma el límite del día: base − deuda − escudo, nunca debajo del piso. */
export function composeLimit(base: number, adjust: number, shieldCut: number, floor: number): LimitBreakdown {
  const afterAdjust = base - adjust;
  const shield = shieldCut > 0 ? Math.round(afterAdjust * shieldCut) : 0;
  const raw = afterAdjust - shield;
  const limit = Math.max(floor, Math.round(raw));
  return { base, adjust, shield, floor, limit, floored: raw < floor && (adjust > 0 || shield > 0) };
}
