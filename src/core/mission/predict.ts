import { addDays, daysBetween, fmtDay, type DayKey } from '@/core/time/dates';

/** Ventana de la predicción: últimos 7 días (más hoy). */
export const PREDICT_WINDOW = 7;
export const PREDICT_MIN_POINTS = 3;
export const PREDICT_MIN_SPAN = 3;
/** Menos de 35 g/semana de baja = estancado. */
export const STALL_KG_DAY = -0.005;
/** Más allá de esto la fecha no significa nada. */
export const MAX_HORIZON_DAYS = 3 * 365;

interface Weighing {
  date: DayKey;
  kg: number;
}

export type Prediction =
  | { kind: 'insufficient'; points: number; span: number }
  | { kind: 'done'; lastKg: number }
  | { kind: 'stalled'; rateKgWeek: number; smoothKg: number }
  | {
      kind: 'eta';
      date: DayKey;
      days: number;
      /** fecha optimista (pendiente − error estándar) */
      early: DayKey;
      /** fecha pesimista (null si con el error podría no bajar) */
      late: DayKey | null;
      /** kg/semana (negativo = bajando) */
      rateKgWeek: number;
      /** peso de hoy según la recta (sin el ruido de la balanza) */
      smoothKg: number;
      /** días respecto del límite: + tarde, − antes */
      vsDeadline: number;
      /** más de 3 años: la fecha no es creíble */
      beyond: boolean;
    };

/** Recta por mínimos cuadrados + error estándar de la pendiente. */
function fit(pts: readonly { x: number; y: number }[]) {
  const n = pts.length;
  const mx = pts.reduce((s, p) => s + p.x, 0) / n;
  const my = pts.reduce((s, p) => s + p.y, 0) / n;
  let sxx = 0;
  let sxy = 0;
  for (const p of pts) {
    sxx += (p.x - mx) ** 2;
    sxy += (p.x - mx) * (p.y - my);
  }
  const b = sxy / sxx;
  const a = my - b * mx;
  const sse = pts.reduce((s, p) => s + (p.y - (a + b * p.x)) ** 2, 0);
  const se = n > 2 ? Math.sqrt(sse / (n - 2) / sxx) : 0;
  return { a, b, se };
}

// −1e-9: evita que 50.0000001 días (error de coma flotante) se convierta en 51
const etaDays = (fromKg: number, targetKg: number, slope: number) => Math.ceil((fromKg - targetKg) / -slope - 1e-9);

/** ¿Cuándo llego a la meta al ritmo real de los últimos 7 días? */
export function predictArrival(weights: readonly Weighing[], targetKg: number, deadline: DayKey, today: DayKey): Prediction {
  const last = weights[weights.length - 1];
  if (last && last.kg <= targetKg) return { kind: 'done', lastKg: last.kg };
  const from = addDays(today, -PREDICT_WINDOW);
  const win = weights.filter((w) => w.date >= from && w.date <= today);
  const dates = win.map((w) => w.date).sort();
  const span = dates.length ? daysBetween(dates[0]!, dates[dates.length - 1]!) : 0;
  if (win.length < PREDICT_MIN_POINTS || span < PREDICT_MIN_SPAN) return { kind: 'insufficient', points: win.length, span };

  const { a, b, se } = fit(win.map((w) => ({ x: daysBetween(from, w.date), y: w.kg })));
  const smoothKg = a + b * PREDICT_WINDOW;
  const rateKgWeek = b * 7;
  if (b >= STALL_KG_DAY) return { kind: 'stalled', rateKgWeek, smoothKg };
  if (smoothKg <= targetKg) return { kind: 'done', lastKg: smoothKg };

  const days = etaDays(smoothKg, targetKg, b);
  const beyond = days > MAX_HORIZON_DAYS;
  const d = Math.min(days, MAX_HORIZON_DAYS);
  const date = addDays(today, d);
  const fast = b - se;
  const slow = b + se;
  const early = addDays(today, Math.min(MAX_HORIZON_DAYS, etaDays(smoothKg, targetKg, fast)));
  const late = slow < STALL_KG_DAY ? addDays(today, Math.min(MAX_HORIZON_DAYS, etaDays(smoothKg, targetKg, slow))) : null;
  return { kind: 'eta', date, days: d, early, late, rateKgWeek, smoothKg, vsDeadline: daysBetween(deadline, date), beyond };
}

/** kg/semana necesarios desde hoy para llegar al límite (Infinity si ya venció). */
export function requiredKgWeek(currentKg: number, targetKg: number, deadline: DayKey, today: DayKey): number {
  const left = daysBetween(today, deadline);
  const kg = Math.max(0, currentKg - targetKg);
  if (kg === 0) return 0;
  return left > 0 ? (kg / left) * 7 : Infinity;
}

export interface PredictionPoint {
  day: DayKey;
  /** días respecto del límite (+ tarde); null = sin fecha */
  vsDeadline: number | null;
  kind: Prediction['kind'];
}

/** Cómo se movió la predicción: la de cada día con los pesajes que había ese día. */
export function predictionHistory(weights: readonly Weighing[], targetKg: number, deadline: DayKey, today: DayKey, days = 14): PredictionPoint[] {
  const out: PredictionPoint[] = [];
  for (let k = days - 1; k >= 0; k--) {
    const day = addDays(today, -k);
    const p = predictArrival(
      weights.filter((w) => w.date <= day),
      targetKg,
      deadline,
      day,
    );
    out.push({ day, kind: p.kind, vsDeadline: p.kind === 'eta' && !p.beyond ? p.vsDeadline : null });
  }
  return out;
}

/** Cambio de la fecha predicha entre el primer y el último día con fecha (− = se adelantó). */
export function predictionDrift(h: readonly PredictionPoint[]): { from: PredictionPoint; to: PredictionPoint; days: number } | null {
  const withDate = h.filter((p) => p.vsDeadline !== null);
  const from = withDate[0];
  const to = withDate[withDate.length - 1];
  if (!from || !to || from === to) return null;
  return { from, to, days: to.vsDeadline! - from.vsDeadline! };
}

/** Umbral de «tarde» con histéresis: tarde si pasa +3 días, en fecha si vuelve a ≤ 0. Entre medio conserva el estado previo. */
export const LATE_ON_DAYS = 3;
export function lateState(p: Prediction, prev: boolean | null): boolean | null {
  if (p.kind === 'done') return false;
  if (p.kind === 'stalled') return true;
  if (p.kind !== 'eta') return prev;
  if (p.beyond || p.vsDeadline > LATE_ON_DAYS) return true;
  if (p.vsDeadline <= 0) return false;
  return prev;
}

export type PredTone = 'ok' | 'active' | 'alert';

/** Tono por llegada: antes/en el límite = verde, hasta 2 días = ámbar, tarde o estancado = rojo. */
export function predictionTone(p: Prediction): PredTone {
  if (p.kind === 'done') return 'ok';
  if (p.kind === 'stalled') return 'alert';
  if (p.kind !== 'eta') return 'active';
  if (p.beyond || p.vsDeadline > 2) return 'alert';
  return p.vsDeadline <= 0 ? 'ok' : 'active';
}

/** Línea corta para la tarjeta compartible. null si no hay predicción que mostrar. */
export function predictionBadge(p: Prediction): { text: string; tone: PredTone } | null {
  if (p.kind === 'stalled') return { text: 'LLEGADA: NUNCA', tone: 'alert' };
  if (p.kind !== 'eta') return null;
  return { text: p.beyond ? 'LLEGADA: +3 AÑOS' : `LLEGADA ${fmtDay(p.date)}`, tone: predictionTone(p) };
}
