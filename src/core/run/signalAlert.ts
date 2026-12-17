import { LOST_S } from '@/core/gps/issue';

/** Aviso (voz y vibración) cuando la señal se pierde en plena carrera, una sola vez por corte, y al volver. */
export const SIGNAL_ALERT_S = 20;

export interface SignalWatch {
  /** desde cuándo no hay lecturas (ms) */
  lostSince: number | null;
  /** ya se avisó este corte */
  alerted: boolean;
}

export const NO_LOSS: SignalWatch = { lostSince: null, alerted: false };

export interface SignalInput {
  now: number;
  /** momento de la última lectura (null: ninguna) */
  lastFixT: number | null;
  /** permiso quitado o ubicación del teléfono apagada */
  blocked: boolean;
  /** corriendo (en pausa no se avisa ni se cuenta) */
  running: boolean;
}

/**
 * Corte: sin lecturas hace más de LOST_S o GPS bloqueado. Se avisa tras SIGNAL_ALERT_S de corte seguido (un túnel
 * corto no molesta); «back» solo si antes se avisó. En pausa el reloj del corte vuelve a cero.
 */
export function watchSignal(w: SignalWatch, i: SignalInput): { w: SignalWatch; event: 'lost' | 'back' | null } {
  if (!i.running) return { w: { ...w, lostSince: null }, event: null };
  const lost = i.blocked || i.lastFixT === null || i.now - i.lastFixT > LOST_S * 1000;
  if (lost) {
    const since = w.lostSince ?? i.now;
    if (!w.alerted && i.now - since >= SIGNAL_ALERT_S * 1000) return { w: { lostSince: since, alerted: true }, event: 'lost' };
    return { w: { ...w, lostSince: since }, event: null };
  }
  return { w: NO_LOSS, event: w.alerted ? 'back' : null };
}
