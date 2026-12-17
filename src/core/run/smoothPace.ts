import type { TrackPoint } from './engine';

/**
 * Ritmo instantáneo suavizado. El ritmo por ventana fija saltaba 1:00/km con cada lectura ruidosa: ilegible en
 * carrera. Acá la velocidad de cada tramo entre lecturas entra a una media exponencial con constante de tiempo TAU:
 * un tramo de 1 s pesa poco, uno de 10 s pesa mucho (lecturas espaciadas no se subestiman). Una lectura loca se
 * diluye; un cambio real de ritmo aparece en ~TAU segundos.
 */
export const SMOOTH_TAU_MS = 12_000;
/** Intervalos: más reactivo (series cortas). */
export const SMOOTH_TAU_FAST_MS = 5_000;
/** Debajo de esto no es correr ni caminar: ritmo «--». */
export const MIN_SPEED_MS = 0.5;
/** Mínimo recorrido en la historia usada para dar un número. */
const MIN_DIST_M = 15;

/** Velocidad suavizada (m/s) del tramo actual, o null si no hay datos suficientes. */
export function smoothSpeed(points: readonly TrackPoint[], tauMs = SMOOTH_TAU_MS): number | null {
  const n = points.length;
  if (n < 2) return null;
  const last = points[n - 1]!;
  // Historia útil: 5·TAU basta (el peso de lo anterior es < 1 %). Nunca cruza una pausa.
  let i = n - 1;
  while (i > 0 && points[i - 1]!.s === last.s && last.e - points[i - 1]!.e <= tauMs * 5) i--;
  if (i === n - 1) return null;
  if (last.d - points[i]!.d < MIN_DIST_M) return null;
  let v: number | null = null;
  for (let k = i + 1; k < n; k++) {
    const a = points[k - 1]!;
    const b = points[k]!;
    const dt = b.e - a.e;
    if (dt <= 0) continue;
    const seg = (b.d - a.d) / (dt / 1000);
    if (v === null) v = seg;
    else v += (1 - Math.exp(-dt / tauMs)) * (seg - v);
  }
  return v;
}

/** Ritmo suavizado en s/km (null: sin datos o casi parado). */
export function smoothPace(points: readonly TrackPoint[], tauMs = SMOOTH_TAU_MS): number | null {
  const v = smoothSpeed(points, tauMs);
  if (v === null || v < MIN_SPEED_MS) return null;
  return 1000 / v;
}
