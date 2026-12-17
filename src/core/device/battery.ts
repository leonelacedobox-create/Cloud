/** Batería del teléfono (Chrome/Android; Safari no la expone: null). */
export interface BatterySample {
  t: number;
  /** 0–100 */
  level: number;
  charging: boolean;
}

interface BatteryManagerLike {
  level: number;
  charging: boolean;
}

export async function readBattery(now = Date.now()): Promise<BatterySample | null> {
  try {
    const nav = navigator as Navigator & { getBattery?: () => Promise<BatteryManagerLike> };
    if (typeof nav.getBattery !== 'function') return null;
    const b = await nav.getBattery();
    if (!Number.isFinite(b.level)) return null;
    return { t: now, level: Math.round(b.level * 100), charging: !!b.charging };
  } catch {
    return null;
  }
}

/** Consumo en %/hora entre la primera y la última muestra sin cargar (null si no alcanza para medir). */
export function drainPerHour(samples: readonly BatterySample[]): number | null {
  const s = samples.filter((x) => !x.charging);
  if (s.length < 2) return null;
  const a = s[0]!;
  const b = s[s.length - 1]!;
  const h = (b.t - a.t) / 3_600_000;
  if (h < 5 / 60) return null; // menos de 5 min: ruido del redondeo al 1 %
  return Math.max(0, (a.level - b.level) / h);
}

/** Minutos de carrera que quedan a ese consumo (dejando un 5 % de reserva para volver). */
export function minutesLeft(level: number, perHour: number | null): number | null {
  if (perHour === null || perHour <= 0) return null;
  return Math.max(0, Math.floor(((level - 5) / perHour) * 60));
}

/** Debajo de esto se sugiere el ahorro extremo antes de salir. */
export const LOW_BATTERY = 25;
