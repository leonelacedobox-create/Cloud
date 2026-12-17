/** Pasos diarios: carga manual (podómetro del teléfono o reloj). */
export const STEPS_MAX = 100_000;
/** Umbral fijo que cuenta como día entrenado: la meta puede ser más alta, nunca más baja. */
export const STEPS_TRAIN = 10_000;
export const STEP_GOALS = [10_000, 12_000, 15_000] as const;
export type StepGoal = (typeof STEP_GOALS)[number];
export const isStepGoal = (v: unknown): v is StepGoal => STEP_GOALS.includes(v as StepGoal);

export const clampSteps = (n: number) => Math.max(0, Math.min(STEPS_MAX, Math.round(n)));

/** Largo de paso caminando ≈ 41,5 % de la altura. */
export const strideM = (heightCm: number) => (heightCm * 0.415) / 100;
export const stepsKm = (steps: number, heightCm: number) => (steps * strideM(heightCm)) / 1000;

/**
 * Kcal de caminar (≈ 0,5 kcal por kg y km), descontando los km ya corridos ese día:
 * el podómetro también cuenta los pasos de la carrera.
 */
export function walkKcal(steps: number, runKm: number, kg: number, heightCm: number): number {
  return Math.round(Math.max(0, stepsKm(steps, heightCm) - runKm) * kg * 0.5);
}

/** Promedio de pasos de los días con registro (los días sin cargar no cuentan como 0). */
export function avgSteps(values: readonly (number | undefined)[]): number | null {
  const v = values.filter((x): x is number => typeof x === 'number' && x > 0);
  return v.length ? Math.round(v.reduce((a, b) => a + b, 0) / v.length) : null;
}
