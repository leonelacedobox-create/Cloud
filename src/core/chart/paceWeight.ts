import type { RunRecord } from '@/core/run/record';
import type { DayKey } from '@/core/time/dates';
import { runPace } from './paceSeries';
import { linearFit, type Fit } from './regression';
import { dec } from '@/core/format/number';

/** Para comparar ritmos hace falta un mínimo de distancia parecida. */
export const PW_MIN_M = 2000;
export const PW_MIN_N = 6;
export const PW_MIN_KG_SPAN = 1.5;
export const PW_MIN_R = 0.3;

export interface PWPoint {
  kg: number;
  paceS: number;
  day: DayKey;
  id: string;
  km: number;
}

export type PWVerdict =
  /** pocos datos o rango de peso chico */
  | { kind: 'insufficient'; need: string }
  /** sin relación clara (|r| bajo) */
  | { kind: 'weak'; fit: Fit }
  /** más liviano = más rápido (lo esperado) */
  | { kind: 'faster'; fit: Fit; sPerKg: number; atTarget: number | null }
  /** más liviano = más lento (fatiga, déficit excesivo) */
  | { kind: 'slower'; fit: Fit; sPerKg: number };

export interface PaceWeight {
  points: PWPoint[];
  verdict: PWVerdict;
  xMin: number;
  xMax: number;
  yMin: number;
  yMax: number;
}

export function paceWeight(runs: readonly RunRecord[], targetKg: number): PaceWeight {
  const points: PWPoint[] = [];
  for (const r of runs) {
    const p = runPace(r);
    if (p === null || r.distanceM < PW_MIN_M || !(r.kg > 30)) continue;
    points.push({ kg: r.kg, paceS: p, day: r.date, id: r.id, km: r.distanceM / 1000 });
  }
  points.sort((a, b) => (a.day < b.day ? -1 : a.day > b.day ? 1 : 0));

  const kgs = points.map((p) => p.kg);
  const span = kgs.length ? Math.max(...kgs) - Math.min(...kgs) : 0;
  let verdict: PWVerdict;
  const fit = linearFit(points.map((p) => ({ x: p.kg, y: p.paceS })));
  if (points.length < PW_MIN_N || span < PW_MIN_KG_SPAN || !fit) {
    const parts: string[] = [];
    if (points.length < PW_MIN_N) parts.push(`${PW_MIN_N - points.length} carrera${PW_MIN_N - points.length === 1 ? '' : 's'} más de ${PW_MIN_M / 1000} km`);
    if (span < PW_MIN_KG_SPAN) parts.push(`${dec(PW_MIN_KG_SPAN - span)} kg más de rango`);
    verdict = { kind: 'insufficient', need: parts.join(' y ') || 'más datos' };
  } else if (Math.abs(fit.r) < PW_MIN_R) verdict = { kind: 'weak', fit };
  else if (fit.b > 0) {
    const proj = fit.a + fit.b * targetKg;
    verdict = { kind: 'faster', fit, sPerKg: fit.b, atTarget: targetKg < Math.min(...kgs) && proj >= 150 && proj <= 1200 ? proj : null };
  } else verdict = { kind: 'slower', fit, sPerKg: -fit.b };

  const showTarget = verdict.kind === 'faster' && verdict.atTarget !== null;
  const xs = showTarget ? [...kgs, targetKg] : kgs;
  const ys = points.map((p) => p.paceS).concat(showTarget && verdict.kind === 'faster' && verdict.atTarget !== null ? [verdict.atTarget] : []);
  const x0 = xs.length ? Math.min(...xs) : targetKg;
  const x1 = xs.length ? Math.max(...xs) : targetKg + 5;
  const xPad = Math.max(0.5, (x1 - x0) * 0.06);
  const y0 = ys.length ? Math.min(...ys) : 300;
  const y1 = ys.length ? Math.max(...ys) : 420;
  const yPad = Math.max(10, (y1 - y0) * 0.1);
  return {
    points,
    verdict,
    xMin: Math.floor((x0 - xPad) * 2) / 2,
    xMax: Math.ceil((x1 + xPad) * 2) / 2,
    yMin: Math.floor((y0 - yPad) / 15) * 15,
    yMax: Math.ceil((y1 + yPad) / 15) * 15,
  };
}
