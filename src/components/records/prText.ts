import type { RunRecordKind } from '@/core/records/records';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { dec, int } from '@/core/format/number';

export const PR_LABEL: Record<RunRecordKind, string> = {
  best1k: 'Mejor 1K',
  best5k: 'Mejor 5K',
  longest: 'Distancia máx.',
  bestPace: 'Ritmo medio ≥3 km',
};

export function prValue(kind: RunRecordKind, v: number): string {
  if (kind === 'longest') return `${dec(v / 1000, 2)} km`;
  if (kind === 'bestPace') return `${fmtPace(v)}/km`;
  return fmtDuration(v);
}

/** Mejora legible: "−11 s", "+1.20 km". */
export function prGain(kind: RunRecordKind, v: number, prev: number): string {
  if (kind === 'longest') return `+${dec((v - prev) / 1000, 2)} km`;
  const s = kind === 'bestPace' ? prev - v : (prev - v) / 1000;
  return `−${int(s)} s`;
}
