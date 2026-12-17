/** Ventana de hidratación: el objetivo se reparte linealmente entre estas horas. */
export const WATER_DAY = { fromH: 7, toH: 21 } as const;
export const WATER_STEP_ML = 250;
/** Atraso a partir del cual se alerta. */
export const WATER_BEHIND_ML = 500;

/** ml que deberías llevar tomados a esta hora (redondeado al vaso). */
export function expectedWaterMl(goalMl: number, now: Date): number {
  const h = now.getHours() + now.getMinutes() / 60;
  const f = Math.min(1, Math.max(0, (h - WATER_DAY.fromH) / (WATER_DAY.toH - WATER_DAY.fromH)));
  return Math.floor((goalMl * f) / WATER_STEP_ML) * WATER_STEP_ML;
}

export type HydrationStatus = 'done' | 'behind' | 'ok';

export function hydration(ml: number, goalMl: number, now: Date) {
  const expected = expectedWaterMl(goalMl, now);
  const deficit = Math.max(0, expected - ml);
  const status: HydrationStatus = ml >= goalMl ? 'done' : deficit >= WATER_BEHIND_ML ? 'behind' : 'ok';
  return { expected, deficit, remaining: Math.max(0, goalMl - ml), status };
}
