import { DEFAULT_FILTER, type FilterConfig } from '@/core/gps/filter';
import {
  CHECKPOINT_BONUS_M,
  CHECKPOINTS,
  checkpointM,
  FRENZY_S,
  FRENZY_X,
  HOT_X,
  hotZoneM,
  LOAD_FACTOR,
  normalizeEvac,
  type EvacConfig,
} from './config';

/**
 * Motor del Protocolo de Evacuación (C2 0.0.101): cálculo puro, sin GPS, sin reloj y sin pantalla.
 * Unidades internas: metros y segundos (km y min/km solo en pantalla).
 *
 * Cada paso: brecha += (velocidad del operador − velocidad de la horda) × dt, con dt de 5 s como máximo (un corte o la
 * app congelada no regala ni cobra minutos de golpe) y la brecha acotada a [0, 2 × ventaja inicial].
 * Extracción: la distancia real recorrida desde la largada llega a la del helicóptero con la brecha > 0.
 * Atrapado: la brecha queda en 0 durante 2 s seguidos (margen por el retraso del GPS).
 *
 * Extras (C2 0.0.105), cada uno con su interruptor: oleadas (frenesí de 40 s a +35 %, cada 2,5 a 4,5 min, en un orden
 * fijo por evacuación), puntos de control (+50 m al 25, 50 y 75 % del camino), carga pesada (tu velocidad cuenta al
 * 90 %), extracción caliente (+25 % en el último tramo) y muestras cada 5 s para el post-mortem.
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
/** Muestras para el post-mortem: cada 5 s; al pasar de 240 se descarta una de cada dos y el paso se duplica. */
const SAMPLE_S = 5;
const MAX_SAMPLES = 240;
/** Primer frenesí: entre 2 y 3 min después del «ya»; los siguientes, entre 2,5 y 4,5 min después del anterior. */
const FIRST_FRENZY_S = [120, 60] as const;
const NEXT_FRENZY_S = [150, 120] as const;

/**
 * Una muestra: [s desde el «ya», m recorridos, m de ventaja, km/h × 10, marcas]. Marcas: 1 = horda acelerada (frenesí
 * o extracción caliente), 2 = punto de control alcanzado en ese momento. Enteros: ocupan poco en el disco.
 */
export type EvacSample = [t: number, d: number, gap: number, v10: number, flags: number];
export const SAMPLE_FAST = 1;
export const SAMPLE_CP = 2;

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
  // ── C2 0.0.105 (una evacuación guardada por una versión anterior los toma en cero) ──
  /** segundos de persecución desde el «ya» (suma de los pasos, con su tope): reloj de oleadas y muestras */
  clockS: number;
  /** cuándo (clockS) termina el frenesí en curso (null: no hay) */
  frenzyUntil: number | null;
  /** cuándo (clockS) larga el próximo frenesí (null: sin oleadas) */
  nextFrenzyS: number | null;
  /** frenesíes desatados */
  frenzies: number;
  /** puntos de control alcanzados */
  cps: number;
  /** lo más cerca que llegó la horda (m) */
  minGapM: number;
  /** último avance real de la distancia (ms): el pico se mide desde ahí, así un corte de GPS no cuenta como salto */
  moveT: number;
  /** muestras para el post-mortem */
  trace: EvacSample[];
  /** paso de las muestras (s): se duplica cada vez que se llenan */
  sampleS: number;
}

export const isLive = (l: EvacLive | null): l is EvacLive => !!l && (l.phase === 'COUNTDOWN' || l.phase === 'ACTIVE' || l.phase === 'CRITICAL');
export const isOver = (l: EvacLive | null): l is EvacLive => !!l && (l.phase === 'EXTRACTED' || l.phase === 'CAUGHT' || l.phase === 'ABORTED');

export const maxGapM = (c: EvacConfig) => c.initialLeadMeters * 2;
/** Velocidad de la horda ahora (m/s), con el frenesí o la extracción caliente. */
const hordeMps = (l: EvacLive) => (l.cfg.hordeSpeedKmh / 3.6) * l.surge;
/** Cuánto cuenta tu velocidad contra la horda: 90 % con carga pesada. */
const loadOf = (c: EvacConfig) => (c.heavyLoad ? LOAD_FACTOR : 1);
/** Tu velocidad contra la horda (m/s): la real, o el 90 % con carga pesada. */
export const effMps = (l: EvacLive) => l.speedMps * loadOf(l.cfg);
export const inFrenzy = (l: EvacLive) => l.frenzyUntil !== null;
/** En el último tramo con «Extracción caliente». */
export const inHotZone = (l: EvacLive) => l.cfg.hotExtraction && l.phase !== 'COUNTDOWN' && leftM(l) <= hotZoneM(l.cfg);
const graceM = (l: EvacLive) => hordeMps(l) * (GRACE_MS / 1000);
/** Metros reales desde la largada (0 durante la cuenta regresiva). */
export const progressM = (l: EvacLive) => (l.phase === 'COUNTDOWN' ? 0 : Math.max(0, l.lastM - l.baseM));
/** Metros que faltan hasta el helicóptero. */
export const leftM = (l: EvacLive) => Math.max(0, l.cfg.extractionDistanceKm * 1000 - progressM(l));

/** Por debajo de esto el operador está frenado (m/s). */
const STALL_MPS = 0.5;
export const stalled = (l: EvacLive) => l.speedMps < STALL_MPS;
/** Diferencia de velocidad con la horda (m/s): positiva, te despegás; negativa, te alcanza (con la carga, si la hay). */
export const edgeMps = (l: EvacLive) => effMps(l) - hordeMps(l);
/** Segundos hasta que la horda cierre la brecha a las velocidades de ahora (null: no se acerca). */
export function catchInS(l: EvacLive): number | null {
  const closing = -edgeMps(l);
  return closing > 0.05 ? Math.max(0, l.gapM) / closing : null;
}

/** Número fijo entre 0 y 1 para la evacuación (`seed`) y el turno `n`: el orden de las oleadas no cambia al recargar. */
export function rand(seed: number, n: number): number {
  let t = (Math.floor(seed) ^ Math.imul(n + 1, 0x9e3779b1)) >>> 0;
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}
const frenzyAfterS = (seed: number, n: number) => {
  const [base, span] = n === 0 ? FIRST_FRENZY_S : NEXT_FRENZY_S;
  return Math.round(base + span * rand(seed, n));
};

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
    clockS: 0,
    frenzyUntil: null,
    nextFrenzyS: cfg.surgeEnabled ? frenzyAfterS(now, 0) : null,
    frenzies: 0,
    cps: 0,
    minGapM: cfg.initialLeadMeters,
    moveT: now,
    trace: [],
    sampleS: SAMPLE_S,
  };
}

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

const flagsOf = (l: EvacLive, cp: boolean) => (l.surge > 1 ? SAMPLE_FAST : 0) | (cp ? SAMPLE_CP : 0);
const sampleOf = (l: EvacLive, cp: boolean): EvacSample => [
  Math.round(l.clockS),
  Math.round(progressM(l)),
  Math.max(0, Math.round(l.gapM)),
  Math.round(l.speedMps * 36),
  flagsOf(l, cp),
];

/** Una de cada dos, salvo las que marcan algo (un punto de control, el borde de un frenesí) y la última. */
function thin(tr: readonly EvacSample[]): EvacSample[] {
  return tr.filter((x, i) => i % 2 === 0 || i === tr.length - 1 || (x[4] & SAMPLE_CP) !== 0 || (x[4] & SAMPLE_FAST) !== ((tr[i - 1]?.[4] ?? 0) & SAMPLE_FAST));
}

/**
 * Agrega una muestra si toca (cada `sampleS`), si pasó algo (punto de control, empieza o termina un frenesí) o si se
 * pide (`force`: el «ya» y el final).
 */
function sampled(l: EvacLive, o: { cp?: boolean; force?: boolean } = {}): EvacLive {
  const last = l.trace[l.trace.length - 1];
  const fast = (flagsOf(l, false) & SAMPLE_FAST) !== ((last?.[4] ?? 0) & SAMPLE_FAST);
  if (!o.force && !o.cp && !fast && last && l.clockS - last[0] < l.sampleS) return l;
  const x = sampleOf(l, !!o.cp);
  let trace = last && last[0] === x[0] && !o.cp && !(last[4] & SAMPLE_CP) ? [...l.trace.slice(0, -1), x] : [...l.trace, x];
  let sampleS = l.sampleS;
  if (trace.length > MAX_SAMPLES) {
    trace = thin(trace);
    sampleS *= 2;
  }
  return { ...l, trace, sampleS };
}

/** Oleadas: termina el frenesí vencido y desata el que toca (a `clockS`). */
function frenzyAt(l: EvacLive, clockS: number): Pick<EvacLive, 'frenzyUntil' | 'nextFrenzyS' | 'frenzies'> {
  let { frenzyUntil, nextFrenzyS, frenzies } = l;
  if (frenzyUntil !== null && clockS >= frenzyUntil) frenzyUntil = null;
  if (frenzyUntil === null && nextFrenzyS !== null && clockS >= nextFrenzyS) {
    frenzies++;
    frenzyUntil = clockS + FRENZY_S;
    nextFrenzyS = frenzyUntil + frenzyAfterS(l.startedAt, frenzies);
  }
  return { frenzyUntil, nextFrenzyS, frenzies };
}

/** Multiplicador de la horda para lo que sigue: frenesí o extracción caliente (no se suman: manda el más fuerte). */
const surgeOf = (l: EvacLive) => Math.max(inFrenzy(l) ? FRENZY_X : 1, inHotZone(l) ? HOT_X : 1);

/**
 * Un paso del motor. `distanceM` es la distancia real de la carrera (la del historial) o la del simulacro.
 * Devuelve el mismo objeto si no hay nada que avanzar.
 */
export function stepEvac(l: EvacLive, now: number, distanceM: number): EvacLive {
  if (!isLive(l)) return l;
  if (l.phase === 'COUNTDOWN') {
    // mientras corre la cuenta, la largada se mueve con el operador: la extracción se mide desde el «ya»
    if (now < l.goAt) return { ...l, baseM: distanceM, lastT: now, lastM: distanceM };
    const go: EvacLive = { ...l, phase: 'ACTIVE', baseM: distanceM, lastT: now, lastM: distanceM, moveT: now };
    return sampled({ ...go, surge: surgeOf(go) }, { force: true });
  }
  const realDt = (now - l.lastT) / 1000;
  if (!(realDt > 0)) return l;
  const dt = Math.min(realDt, MAX_DT_S);
  const dM = Math.max(0, distanceM - l.lastM);
  // El pico se mide desde el último avance real (1 s como mínimo): una lectura que llega 0,2 s después del reloj no es
  // un salto de 30 m/s, y los metros que trae la primera lectura después de un corte de GPS tampoco (C2 0.0.105: antes
  // se perdían para la brecha).
  const span = Math.max(realDt, (now - l.moveT) / 1000, 1);
  const spike = !l.sim && dM / span > MAX_PLAYER_MPS;
  const vp = spike ? 0 : dM / realDt;
  const vh = hordeMps(l);
  // Dentro del margen la brecha puede quedar negativa (la horda encima) hasta lo que la horda cubre en ese margen: si
  // se cortara en 0, cada lectura que llega tarde con sus metros reiniciaba el margen y nunca te atrapaban.
  const raw = clamp(l.gapM + (vp * loadOf(l.cfg) - vh) * dt, -graceM(l), maxGapM(l.cfg));
  // restos de coma flotante (1e-14 m) no son ventaja ni deuda
  let gapM = Math.abs(raw) < 1e-6 ? 0 : raw;
  // tras un corte, el promedio toma la velocidad de todo el corte (no un pico por la lectura que trae todo junto)
  const vAvg = spike ? 0 : span - realDt > 2 ? dM / span : vp;
  const a = dt / (SPEED_TAU_S + dt);
  const clockS = l.clockS + dt;
  let next: EvacLive = {
    ...l,
    lastT: now,
    lastM: Math.max(l.lastM, distanceM),
    moveT: dM > 0 ? now : l.moveT,
    hordeM: l.hordeM + vh * dt,
    speedMps: l.speedMps + a * (vAvg - l.speedMps),
    clockS,
    ...frenzyAt(l, clockS),
  };
  // puntos de control: un señuelo por cada uno (si una lectura salta dos, cuentan los dos)
  let cps = l.cps;
  if (l.cfg.checkpoints) {
    while (cps < CHECKPOINTS.length && progressM(next) >= checkpointM(l.cfg, cps)) {
      cps++;
      gapM = Math.min(maxGapM(l.cfg), gapM + CHECKPOINT_BONUS_M);
    }
  }
  next = { ...next, gapM, cps, minGapM: Math.min(l.minGapM, Math.max(0, Math.round(gapM))), zeroSince: gapM > 0 ? null : (l.zeroSince ?? now) };
  next = { ...next, surge: surgeOf(next) };
  const cp = cps > l.cps;
  if (gapM > 0 && progressM(next) >= l.cfg.extractionDistanceKm * 1000) return sampled({ ...next, phase: 'EXTRACTED', endedAt: now }, { force: true, cp });
  if (next.zeroSince !== null && now - next.zeroSince >= GRACE_MS) return sampled({ ...next, phase: 'CAUGHT', endedAt: now }, { force: true, cp });
  return sampled({ ...next, phase: gapM < CRITICAL_M ? 'CRITICAL' : 'ACTIVE' }, { cp });
}

/**
 * Panel de prueba del simulacro: desata un frenesí ya (40 s a +35 %), con o sin «Oleadas». El próximo programado se
 * corre para no encimarse.
 */
export function forceFrenzy(l: EvacLive): EvacLive {
  if (l.phase !== 'ACTIVE' && l.phase !== 'CRITICAL') return l;
  const frenzyUntil = l.clockS + FRENZY_S;
  const next = { ...l, frenzyUntil, frenzies: l.frenzies + 1, nextFrenzyS: l.nextFrenzyS === null ? null : Math.max(l.nextFrenzyS, frenzyUntil + 60) };
  return sampled({ ...next, surge: surgeOf(next) });
}

/** Cortada a mano (Finalizar, Terminar simulacro) antes de resolverse. */
export function abortEvac(l: EvacLive, now: number): EvacLive {
  if (!isLive(l)) return l;
  const out: EvacLive = { ...l, phase: 'ABORTED', endedAt: now };
  return l.phase === 'COUNTDOWN' ? out : sampled(out, { force: true });
}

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
/** Número opcional (campo nuevo): si falta o está roto, el valor por defecto. */
const opt = (v: unknown, def: number) => (fin(v) ? v : def);
const optOrNull = (v: unknown, def: number | null) => (v === null || fin(v) ? v : def);

/** Tope de muestras leídas (las de un respaldo tocado a mano no llenan el disco). */
const MAX_TRACE = 400;

/** Muestras leídas del disco o de un respaldo: lo que no son cinco números se descarta; en orden y con su tope. */
export function parseTrace(d: unknown): EvacSample[] {
  if (!Array.isArray(d)) return [];
  const out: EvacSample[] = [];
  for (const x of d) {
    if (!Array.isArray(x) || x.length !== 5 || !x.every(fin)) continue;
    const [t, dist, gap, v10, flags] = x as number[];
    if (out.length && t! < out[out.length - 1]![0]) continue;
    out.push([Math.max(0, Math.round(t!)), Math.max(0, Math.round(dist!)), Math.max(0, Math.round(gap!)), clamp(Math.round(v10!), 0, 900), Math.round(flags!) & 3]);
    if (out.length >= MAX_TRACE) break;
  }
  return out;
}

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
    // campos de C2 0.0.105: una evacuación guardada antes sigue sin oleadas ni muestras viejas
    clockS: Math.max(0, opt(l.clockS, 0)),
    frenzyUntil: optOrNull(l.frenzyUntil, null),
    nextFrenzyS: optOrNull(l.nextFrenzyS, null),
    frenzies: clamp(Math.round(opt(l.frenzies, 0)), 0, 1000),
    cps: clamp(Math.round(opt(l.cps, 0)), 0, CHECKPOINTS.length),
    minGapM: clamp(opt(l.minGapM, Math.max(0, l.gapM as number)), 0, maxGapM(cfg)),
    moveT: opt(l.moveT, l.lastT as number),
    trace: parseTrace(l.trace),
    sampleS: clamp(opt(l.sampleS, SAMPLE_S), SAMPLE_S, 3600),
  };
}
