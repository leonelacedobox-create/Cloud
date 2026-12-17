/** Escala lineal mínima (dominio → rango). */
export interface Linear {
  (v: number): number;
  invert(px: number): number;
}

export function linear(d0: number, d1: number, r0: number, r1: number): Linear {
  const span = d1 - d0 || 1;
  const k = (r1 - r0) / span;
  const f = ((v: number) => r0 + (v - d0) * k) as Linear;
  f.invert = (px: number) => d0 + (px - r0) / k;
  return f;
}

const STEPS = [0.1, 0.2, 0.25, 0.5, 1, 2, 2.5, 5, 10, 20, 25, 50, 100];

/** Paso "redondo" para ~n marcas en el intervalo. */
export function niceStep(span: number, n = 4): number {
  const raw = Math.abs(span) / Math.max(1, n);
  return STEPS.find((s) => s >= raw) ?? STEPS[STEPS.length - 1]!;
}

/** Marcas redondas dentro de [lo, hi]. */
/** Tope del eje redondeado hacia arriba a un paso «lindo» (nunca por debajo del dato). */
export function niceMax(hi: number, n = 4): number {
  if (!(hi > 0)) return 1;
  const step = niceStep(hi, n);
  return Math.ceil(hi / step - 1e-9) * step;
}

export function ticks(lo: number, hi: number, n = 4): number[] {
  const step = niceStep(hi - lo, n);
  const out: number[] = [];
  const first = Math.ceil(lo / step - 1e-9) * step;
  for (let v = first; v <= hi + 1e-9; v += step) out.push(Math.round(v / step) * step);
  return out.map((v) => +v.toFixed(2));
}

/** Índice del elemento con x más cercano (lista ordenada por x). −1 si vacía. */
export function nearestIndex(xs: readonly number[], x: number): number {
  if (xs.length === 0) return -1;
  let lo = 0;
  let hi = xs.length - 1;
  while (hi - lo > 1) {
    const mid = (lo + hi) >> 1;
    if (xs[mid]! <= x) lo = mid;
    else hi = mid;
  }
  return Math.abs(xs[lo]! - x) <= Math.abs(xs[hi]! - x) ? lo : hi;
}

/** SVG path de una polilínea. */
export function pathOf(pts: readonly { x: number; y: number }[]): string {
  return pts.map((p, i) => `${i ? 'L' : 'M'}${p.x.toFixed(1)},${p.y.toFixed(1)}`).join('');
}
