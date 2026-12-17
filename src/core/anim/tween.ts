/** Curva de salida cúbica: rápida al principio, frena al llegar. */
export const easeOutCubic = (k: number): number => 1 - (1 - Math.min(1, Math.max(0, k))) ** 3;

/** Valor intermedio entre a y b en el instante k (0–1) con easing. */
export const tweenAt = (a: number, b: number, k: number): number => a + (b - a) * easeOutCubic(k);

/** Duración del conteo: proporcional al salto, acotada (saltos chicos no se animan largo). */
export function tweenMs(a: number, b: number, unit = 1, min = 250, max = 700): number {
  const steps = Math.abs(b - a) / unit;
  return Math.round(Math.min(max, Math.max(min, 120 * Math.log10(1 + steps) + min)));
}
