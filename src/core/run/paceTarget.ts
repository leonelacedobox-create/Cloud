/** Margen (s/km) alrededor del objetivo que todavía cuenta como «en ritmo». */
export const PACE_TOL_S = 5;

export type PaceVerdict = 'ahead' | 'on' | 'behind';

/** Ritmo actual contra el objetivo (menos s/km = más rápido). null: falta alguno de los dos. */
export function paceVerdict(pace: number | null, target: number | null, tol = PACE_TOL_S): PaceVerdict | null {
  if (pace === null || target === null || !Number.isFinite(pace)) return null;
  const diff = pace - target;
  if (diff > tol) return 'behind';
  if (diff < -tol) return 'ahead';
  return 'on';
}

/** Diferencia firmada en s/km: negativa = más rápido que el objetivo. */
export const paceDiff = (pace: number, target: number) => Math.round(pace - target);

export interface PacePreset {
  label: string;
  paceS: number;
}

/**
 * Atajos de objetivo a partir de tu ritmo habitual: igualarlo no alcanza para bajar, así que se ofrecen 10 y 20
 * s/km más rápido. Sin historial: 6:00, 5:30, 5:00.
 */
export function pacePresets(usual: number | null): PacePreset[] {
  if (usual === null) return [360, 330, 300].map((p) => ({ label: '', paceS: p }));
  return [
    { label: 'Habitual', paceS: usual },
    { label: '−10 s', paceS: Math.max(120, usual - 10) },
    { label: '−20 s', paceS: Math.max(120, usual - 20) },
  ];
}
