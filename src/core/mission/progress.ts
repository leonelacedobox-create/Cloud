/** % completado de la misión de peso (sin recortar: <0 = retroceso, >100 = superada). */
export function progressPct(start: number, current: number, target: number): number {
  const total = start - target;
  if (total <= 0) return 100;
  return ((start - current) / total) * 100;
}

export const clampPct = (p: number) => Math.min(100, Math.max(0, p));
