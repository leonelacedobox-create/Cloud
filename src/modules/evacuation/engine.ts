import { DEFAULT_FILTER, type FilterConfig } from '@/core/gps/filter';
import { normalizeEvac, type EvacConfig } from './config';

/**
 * Motor del Protocolo de Evacuación (C2 0.0.101): cálculo puro, sin GPS, sin reloj y sin pantalla.
 * Unidades internas: metros y segundos (km y min/km solo en pantalla).
 *
 * Cada paso: brecha += (velocidad del operador − velocidad de la horda) × dt, con dt de 5 s como máximo (un corte o la
 * app congelada no regala ni cobra minutos de golpe) y la brecha acotada a [0, 2 × ventaja inicial].
 * Extracción: la distancia real recorrida desde la largada llega a la del helicóptero con la brecha > 0.
 * Atrapado: la brecha queda en 0 durante 2 s seguidos (margen por el retraso del GPS).
 */

export type EvacPhase = 'IDLE' | 'COUNTDOWN' | 'ACTIVE' | 'CRITICAL' | 'EXTRACTED' | 'CAUGHT' | 'ABORTED';

/** Cuenta regresiva antes de que la horda arranque: tiempo para guardar el teléfono. */
export const COUNTDOWN_MS = 10_000;
/** Paso máximo de tiempo por tick. */
const MAX_DT_S = 5;
/** Bajo esta brecha: estado crítico. */
const CRITICAL_M = 50;
/** Margen con la brecha en 0 antes de dar por atrapado al operador. */
const GRACE_MS = 2000;
/** Más rápido que esto no es un humano: el tramo no suma a la brecha (salvo en simulacro). */
const MAX_PLAYER_MPS = 25;
/** Precisión máxima aceptada en evacuación, y la de respaldo tras 10 s sin una lectura válida. */
export const EVAC_ACCURACY_M = 35;
const STALE_ACCURACY_M = 50;
const STALE_FIX_MS = 10_000;
/** Constante de tiempo del promedio de la velocidad del operador (s). */
const SPEED_TAU_S = 5;

export interface EvacLive {
  phase: EvacPhase;
  /** simulacro: sin GPS, no se guarda en el historial */
  sim: boolean;
  /** configuración congelada al largar (cambiarla a mitad de carrera no afecta) */
  cfg: EvacConfig;
  startedAt: number;
  /** fin de la cuenta regresiva: ahí arranca la horda */
  goAt: number;
  /** distancia real recorrida al largar (la de la cuenta regresiva no cuenta para la extracción) */
  baseM: number;
  lastT: number;
  lastM: number;
  gapM: number;
  /** metros que avanzó la horda */
  hordeM: number;
  /** velocidad del operador, promediada (m/s) */
  speedMps: number;
  /** multiplicador de oleada (1 = velocidad configurada) */
  surge: number;
  /** desde cuándo la brecha está en 0 (null: no está) */
  zeroSince: number | null;
  endedAt: number | null;
}

export const isLive = (l: EvacLive | null): l is EvacLive => !!l && (l.phase === 'COUNTDOWN' || l.phase === 'ACTIVE' || l.phase === 'CRITICAL');
export const isOver = (l: EvacLive | null): l is EvacLive => !!l && (l.phase === 'EXTRACTED' || l.phase === 'CAUGHT' || l.phase === 'ABORTED');

export const maxGapM = (c: EvacConfig) => c.initialLeadMeters * 2;
const hordeMps = (l: EvacLive) => (l.cfg.hordeSpeedKmh / 3.6) * l.surge;
const graceM = (l: EvacLive) => hordeMps(l) * (GRACE_MS / 1000);
/** Metros reales desde la largada (0 durante la cuenta regresiva). */
export const progressM = (l: EvacLive) => (l.phase === 'COUNTDOWN' ? 0 : Math.max(0, l.lastM - l.baseM));
/** Metros que faltan hasta el helicóptero. */
export const leftM = (l: EvacLive) => Math.max(0, l.cfg.extractionDistanceKm * 1000 - progressM(l));

/** Por debajo de esto el operador está frenado (m/s). */
const STALL_MPS = 0.5;
export const stalled = (l: EvacLive) => l.speedMps < STALL_MPS;
/** Diferencia de velocidad con la horda (m/s): positiva, te despegás; negativa, te alcanza. */
export const edgeMps = (l: EvacLive) => l.speedMps - hordeMps(l);
/** Segundos hasta que la horda cierre la brecha a las velocidades de ahora (null: no se acerca). */
export function catchInS(l: EvacLive): number | null {
  const closing = -edgeMps(l);
  return closing > 0.05 ? Math.max(0, l.gapM) / closing : null;
}

export function startEvac(cfg: EvacConfig, now: number, o: { sim: boolean; distanceM: number }): EvacLive {
  return {
    phase: 'COUNTDOWN',
    sim: o.sim,
    cfg,
    startedAt: now,
    goAt: now + COUNTDOWN_MS,
    baseM: o.distanceM,
    lastT: now,
    lastM: o.distanceM,
    gapM: cfg.initialLeadMeters,
    hordeM: 0,
    speedMps: 0,
    surge: 1,
    zeroSince: null,
    endedAt: null,
  };
}

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

/**
 * Un paso del motor. `distanceM` es la distancia real de la carrera (la del historial) o la del simulacro.
 * Devuelve el mismo objeto si no hay nada que avanzar.
 */
export function stepEvac(l: EvacLive, now: number, distanceM: number): EvacLive {
  if (!isLive(l)) return l;
  if (l.phase === 'COUNTDOWN') {
    // mientras corre la cuenta, la largada se mueve con el operador: la extracción se mide desde el «ya»
    if (now < l.goAt) return { ...l, baseM: distanceM, lastT: now, lastM: distanceM };
    return { ...l, phase: 'ACTIVE', baseM: distanceM, lastT: now, lastM: distanceM };
  }
  const realDt = (now - l.lastT) / 1000;
  if (!(realDt > 0)) return l;
  const dt = Math.min(realDt, MAX_DT_S);
  const dM = Math.max(0, distanceM - l.lastM);
  // el pico se mide sobre 1 s como mínimo: una lectura que llega 0,2 s después del reloj no es un salto de 30 m/s
  const spike = !l.sim && dM / Math.max(realDt, 1) > MAX_PLAYER_MPS;
  const vp = spike ? 0 : dM / realDt;
  const vh = hordeMps(l);
  // Dentro del margen la brecha puede quedar negativa (la horda encima) hasta lo que la horda cubre en ese margen: si
  // se cortara en 0, cada lectura que llega tarde con sus metros reiniciaba el margen y nunca te atrapaban.
  const raw = clamp(l.gapM + (vp - vh) * dt, -graceM(l), maxGapM(l.cfg));
  // restos de coma flotante (1e-14 m) no son ventaja ni deuda
  const gapM = Math.abs(raw) < 1e-6 ? 0 : raw;
  const a = dt / (SPEED_TAU_S + dt);
  const next: EvacLive = {
    ...l,
    lastT: now,
    lastM: Math.max(l.lastM, distanceM),
    gapM,
    hordeM: l.hordeM + vh * dt,
    speedMps: l.speedMps + a * (vp - l.speedMps),
    zeroSince: gapM > 0 ? null : (l.zeroSince ?? now),
  };
  if (gapM > 0 && progressM(next) >= l.cfg.extractionDistanceKm * 1000) return { ...next, phase: 'EXTRACTED', endedAt: now };
  if (next.zeroSince !== null && now - next.zeroSince >= GRACE_MS) return { ...next, phase: 'CAUGHT', endedAt: now };
  return { ...next, phase: gapM < CRITICAL_M ? 'CRITICAL' : 'ACTIVE' };
}

/** Cortada a mano (Finalizar, Terminar simulacro) antes de resolverse. */
export const abortEvac = (l: EvacLive, now: number): EvacLive => (isLive(l) ? { ...l, phase: 'ABORTED', endedAt: now } : l);

/**
 * Filtro de lecturas de la carrera mientras dura una evacuación: precisión peor que 35 m afuera, salvo que lleve más
 * de 10 s sin una lectura válida (ahí entra hasta 50 m para no congelar la persecución). El tope de velocidad, el de
 * ruido y el re-anclado son los de siempre (11 m/s: más estricto que los 25 m/s del motor).
 * `lastValidT`: la última lectura aceptada del tramo o, si todavía no hubo, el arranque del tramo.
 */
export function evacFilter(lastValidT: number, fixT: number): FilterConfig {
  return { ...DEFAULT_FILTER, maxAccuracyM: fixT - lastValidT > STALE_FIX_MS ? STALE_ACCURACY_M : EVAC_ACCURACY_M };
}

// ── Lectura del disco (la evacuación en curso sobrevive a un cierre de la app) ──

const PHASES: readonly EvacPhase[] = ['COUNTDOWN', 'ACTIVE', 'CRITICAL', 'EXTRACTED', 'CAUGHT', 'ABORTED'];
const fin = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
const finOrNull = (v: unknown): v is number | null => v === null || fin(v);

export function parseLive(d: unknown): EvacLive | null {
  if (typeof d !== 'object' || d === null || Array.isArray(d)) return null;
  const l = d as Record<string, unknown>;
  if (!PHASES.includes(l.phase as EvacPhase) || typeof l.sim !== 'boolean') return null;
  const nums = ['startedAt', 'goAt', 'baseM', 'lastT', 'lastM', 'gapM', 'hordeM', 'speedMps', 'surge'] as const;
  if (!nums.every((k) => fin(l[k])) || !finOrNull(l.zeroSince) || !finOrNull(l.endedAt)) return null;
  const cfg = normalizeEvac(l.cfg);
  return {
    phase: l.phase as EvacPhase,
    sim: l.sim,
    cfg,
    startedAt: l.startedAt as number,
    goAt: l.goAt as number,
    baseM: Math.max(0, l.baseM as number),
    lastT: l.lastT as number,
    lastM: Math.max(0, l.lastM as number),
    gapM: clamp(l.gapM as number, -maxGapM(cfg), maxGapM(cfg)),
    hordeM: Math.max(0, l.hordeM as number),
    speedMps: clamp(l.speedMps as number, 0, MAX_PLAYER_MPS),
    surge: clamp(l.surge as number, 1, 3),
    zeroSince: l.zeroSince as number | null,
    endedAt: l.endedAt as number | null,
  };
}
