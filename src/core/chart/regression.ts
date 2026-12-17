export interface Fit {
  /** ordenada: y en x = 0 */
  a: number;
  /** pendiente: Δy por unidad de x */
  b: number;
  /** correlación de Pearson (−1…1) */
  r: number;
  n: number;
}

/** Mínimos cuadrados y = a + b·x. null si hay < 2 puntos o x no varía. */
export function linearFit(pts: readonly { x: number; y: number }[]): Fit | null {
  const n = pts.length;
  if (n < 2) return null;
  let sx = 0;
  let sy = 0;
  for (const p of pts) {
    sx += p.x;
    sy += p.y;
  }
  const mx = sx / n;
  const my = sy / n;
  let sxx = 0;
  let syy = 0;
  let sxy = 0;
  for (const p of pts) {
    const dx = p.x - mx;
    const dy = p.y - my;
    sxx += dx * dx;
    syy += dy * dy;
    sxy += dx * dy;
  }
  if (sxx === 0) return null;
  const b = sxy / sxx;
  return { a: my - b * mx, b, r: syy === 0 ? 0 : sxy / Math.sqrt(sxx * syy), n };
}
