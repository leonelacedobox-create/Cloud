/** Más de 48 h sin carrera ni sesión de fuerza: operador inactivo. */
export const INACTIVE_H = 48;
/** Desde las 36 h, aviso previo. */
export const IDLE_WARN_H = 36;

export type ActivityState = 'active' | 'idle' | 'inactive';

export interface Inactivity {
  state: ActivityState;
  /** horas desde la última actividad (o desde el arranque si nunca entrenó) */
  hours: number;
  /** instante de la última actividad, null si nunca */
  lastTs: number | null;
  /** horas que faltan para pasar a inactivo (0 si ya lo está) */
  leftH: number;
}

/**
 * Estado de actividad: última carrera (fin) o serie de fuerza registrada. Sin ninguna, cuenta desde el
 * arranque de la misión: el alta no compra 48 h de gracia infinitas.
 */
export function inactivity(lastTs: number | null, since: number, now: number): Inactivity {
  const ref = lastTs ?? since;
  const hours = Math.max(0, (now - ref) / 3_600_000);
  const state: ActivityState = hours > INACTIVE_H ? 'inactive' : hours >= IDLE_WARN_H ? 'idle' : 'active';
  return { state, hours: Math.floor(hours), lastTs, leftH: Math.max(0, Math.ceil(INACTIVE_H - hours)) };
}

/** Última actividad entre carreras y series de fuerza. */
export function lastActivityTs(runs: readonly { endedAt: number }[], strength: readonly { ts: number }[] = []): number | null {
  let t = -Infinity;
  for (const r of runs) if (r.endedAt > t) t = r.endedAt;
  for (const s of strength) if (s.ts > t) t = s.ts;
  return Number.isFinite(t) ? t : null;
}
