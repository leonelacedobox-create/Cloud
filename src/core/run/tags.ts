/** Etiquetas de terreno y clima: explican un ritmo malo sin que pase por excusa (los datos dicen cuánto pesa cada una). */
export const RUN_TAGS = [
  { id: 'asfalto', label: 'Asfalto', group: 'terreno' },
  { id: 'tierra', label: 'Tierra', group: 'terreno' },
  { id: 'pista', label: 'Pista', group: 'terreno' },
  { id: 'trail', label: 'Cerro', group: 'terreno' },
  { id: 'cinta', label: 'Cinta', group: 'terreno' },
  { id: 'calor', label: 'Calor', group: 'clima' },
  { id: 'frio', label: 'Frío', group: 'clima' },
  { id: 'lluvia', label: 'Lluvia', group: 'clima' },
  { id: 'viento', label: 'Viento', group: 'clima' },
  { id: 'noche', label: 'Noche', group: 'clima' },
] as const;

export type RunTag = (typeof RUN_TAGS)[number]['id'];
const IDS = new Set<string>(RUN_TAGS.map((t) => t.id));
export const isRunTag = (v: unknown): v is RunTag => typeof v === 'string' && IDS.has(v);
export const tagLabel = (id: RunTag) => RUN_TAGS.find((t) => t.id === id)!.label;

/** Sin repetidos, en el orden de la lista. */
export function parseTags(v: unknown): RunTag[] {
  if (!Array.isArray(v)) return [];
  const set = new Set(v.filter(isRunTag));
  return RUN_TAGS.map((t) => t.id).filter((id) => set.has(id));
}

/** Terreno: uno solo (cambiarlo reemplaza el anterior). Clima: varios. */
export function toggleTag(tags: readonly RunTag[], id: RunTag): RunTag[] {
  if (tags.includes(id)) return tags.filter((t) => t !== id);
  const group = RUN_TAGS.find((t) => t.id === id)!.group;
  const kept = group === 'terreno' ? tags.filter((t) => RUN_TAGS.find((x) => x.id === t)!.group !== 'terreno') : [...tags];
  return parseTags([...kept, id]);
}

interface Pacey {
  distanceM: number;
  durationMs: number;
  tags?: readonly RunTag[];
}

export interface TagPace {
  tag: RunTag;
  runs: number;
  paceS: number;
  /** s/km contra el ritmo de las carreras sin esa etiqueta (+ = más lento) */
  vsRest: number | null;
}

const paceOf = (rs: readonly Pacey[]) => {
  const m = rs.reduce((s, r) => s + r.distanceM, 0);
  return m > 0 ? rs.reduce((s, r) => s + r.durationMs / 1000, 0) / (m / 1000) : null;
};

/** Ritmo medio (ponderado por distancia) con cada etiqueta contra el resto. Sólo carreras de 1 km o más. */
export function tagPaces(runs: readonly Pacey[], minRuns = 2): TagPace[] {
  const ok = runs.filter((r) => r.distanceM >= 1000 && r.durationMs > 0);
  const out: TagPace[] = [];
  for (const { id } of RUN_TAGS) {
    const withT = ok.filter((r) => r.tags?.includes(id));
    if (withT.length < minRuns) continue;
    const rest = ok.filter((r) => !r.tags?.includes(id));
    const p = paceOf(withT)!;
    const pr = paceOf(rest);
    out.push({ tag: id, runs: withT.length, paceS: p, vsRest: pr === null ? null : Math.round(p - pr) });
  }
  return out;
}
