/** Rango táctico: se exige AMBAS condiciones (kg perdidos y km acumulados). */
export interface Rank {
  id: string;
  name: string;
  kg: number;
  km: number;
  motto: string;
}

export const RANKS: readonly Rank[] = [
  { id: 'recluta', name: 'Recluta', kg: 0, km: 0, motto: 'Todavía no demostraste nada.' },
  { id: 'soldado', name: 'Soldado', kg: 2, km: 20, motto: 'Arrancaste. No alcanza.' },
  { id: 'cabo', name: 'Cabo', kg: 4, km: 50, motto: 'Constancia mínima detectada.' },
  { id: 'sargento', name: 'Sargento', kg: 7, km: 100, motto: 'Ya no sos el de antes.' },
  { id: 'ejecutor', name: 'Ejecutor', kg: 10, km: 175, motto: 'Cumplís órdenes sin discutir.' },
  { id: 'comando', name: 'Comando', kg: 15, km: 275, motto: 'Disciplina operativa total.' },
  { id: 'maquina', name: 'Máquina', kg: 20, km: 400, motto: 'Sin excusas. Sin freno.' },
  { id: 'leyenda', name: 'Leyenda', kg: 30, km: 600, motto: 'Rango máximo. Mantenelo.' },
];

export interface RankStatus {
  index: number;
  rank: Rank;
  next: Rank | null;
  /** Avance hacia el próximo rango por eje (0..1), desde el umbral actual. */
  progress: { kg: number; km: number };
  need: { kg: number; km: number };
  /** Eje que más frena el ascenso. */
  bottleneck: 'kg' | 'km' | null;
}

const frac = (v: number, from: number, to: number) => (to <= from ? 1 : Math.min(1, Math.max(0, (v - from) / (to - from))));

export function rankFor(kgLost: number, km: number): RankStatus {
  const kgv = Math.max(0, kgLost);
  const kmv = Math.max(0, km);
  let index = 0;
  for (let i = 0; i < RANKS.length; i++) if (kgv >= RANKS[i]!.kg && kmv >= RANKS[i]!.km) index = i;
  const rank = RANKS[index]!;
  const next = RANKS[index + 1] ?? null;
  if (!next) return { index, rank, next, progress: { kg: 1, km: 1 }, need: { kg: 0, km: 0 }, bottleneck: null };
  const progress = { kg: frac(kgv, rank.kg, next.kg), km: frac(kmv, rank.km, next.km) };
  const need = { kg: Math.max(0, next.kg - kgv), km: Math.max(0, next.km - kmv) };
  const bottleneck = progress.kg === progress.km ? null : progress.kg < progress.km ? 'kg' : 'km';
  return { index, rank, next, progress, need, bottleneck };
}
