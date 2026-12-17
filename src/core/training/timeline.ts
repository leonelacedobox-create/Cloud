import { MOVES, REST_MET, type MoveId } from './moves';

export type StepKind = 'prep' | 'work' | 'rest';

export interface Step {
  kind: StepKind;
  /** segundos */
  s: number;
  move?: MoveId;
  /** rótulo libre (p. ej. «Serie 2/4») */
  tag?: string;
  /** ejercicio salteado antes de terminar */
  cut?: boolean;
}

export interface Timeline {
  steps: readonly Step[];
  /** inicio de cada paso en ms desde el arranque */
  starts: readonly number[];
  totalMs: number;
}

export function buildTimeline(steps: readonly Step[]): Timeline {
  const starts: number[] = [];
  let t = 0;
  for (const s of steps) {
    starts.push(t);
    t += Math.max(0, s.s) * 1000;
  }
  return { steps, starts, totalMs: t };
}

export interface Position {
  index: number;
  step: Step | null;
  /** ms que faltan del paso actual */
  leftMs: number;
  /** ms transcurridos del paso actual */
  inMs: number;
  finished: boolean;
  /** próximo paso de trabajo (para anunciarlo durante el descanso) */
  next: Step | null;
}

/** Dónde está la rutina a `elapsedMs` del arranque (tiempo absoluto: no se desfasa si el teléfono frena el timer). */
export function positionAt(tl: Timeline, elapsedMs: number): Position {
  const e = Math.max(0, elapsedMs);
  if (e >= tl.totalMs || !tl.steps.length) return { index: tl.steps.length, step: null, leftMs: 0, inMs: 0, finished: true, next: null };
  let lo = 0;
  let hi = tl.starts.length - 1;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if ((tl.starts[mid] ?? 0) <= e) lo = mid;
    else hi = mid - 1;
  }
  const step = tl.steps[lo] ?? null;
  const start = tl.starts[lo] ?? 0;
  const end = start + (step?.s ?? 0) * 1000;
  const next = tl.steps.slice(lo + 1).find((s) => s.kind === 'work') ?? null;
  return { index: lo, step, leftMs: end - e, inMs: e - start, finished: false, next };
}

/** Segundos de trabajo y kcal hasta `elapsedMs` (sirve para guardar una rutina cortada a la mitad). */
export function doneUntil(tl: Timeline, elapsedMs: number, kg: number): { workS: number; totalS: number; kcal: number } {
  const e = Math.min(Math.max(0, elapsedMs), tl.totalMs);
  let workS = 0;
  let kcalSum = 0;
  tl.steps.forEach((st, i) => {
    const start = tl.starts[i] ?? 0;
    const s = Math.max(0, Math.min(st.s, (e - start) / 1000));
    if (s <= 0) return;
    const met = st.kind === 'work' && st.move ? MOVES[st.move].met : st.kind === 'rest' ? REST_MET : 0;
    if (st.kind === 'work') workS += s;
    kcalSum += (met * kg * s) / 3600;
  });
  return { workS: Math.round(workS), totalS: Math.round(e / 1000), kcal: Math.round(kcalSum * 10) / 10 };
}

/** Cuenta regresiva hablada: los últimos 3 segundos de cada paso. Devuelve el número a decir o null. */
export function countdownBeat(prevLeftMs: number, leftMs: number): 3 | 2 | 1 | null {
  for (const n of [3, 2, 1] as const) if (prevLeftMs > n * 1000 && leftMs <= n * 1000) return n;
  return null;
}

export const workSteps = (tl: Timeline) => tl.steps.filter((s) => s.kind === 'work').length;
