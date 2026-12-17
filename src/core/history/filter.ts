/** Filtros y orden del historial de carreras. Lógica pura: período, distancia, tipo, etiquetas, notas y orden. */
import type { RunRecord } from '@/core/run/record';
import { RUN_TAGS, type RunTag } from '@/core/run/tags';
import { addDays, type DayKey } from '@/core/time/dates';

export type RunPeriod = 'all' | '7' | '30' | '90' | '365';
export type RunDist = 'all' | 'short' | 'mid' | 'long' | 'xl';
export type RunKind = 'all' | 'gps' | 'manual' | 'intervals' | 'test';
export type RunSort = 'new' | 'old' | 'dist' | 'pace';

export interface RunFilter {
  period: RunPeriod;
  dist: RunDist;
  kind: RunKind;
  tags: RunTag[];
  /** texto a buscar en las notas */
  q: string;
  sort: RunSort;
}

export const DEFAULT_FILTER: RunFilter = { period: 'all', dist: 'all', kind: 'all', tags: [], q: '', sort: 'new' };
export const Q_MAX = 40;

export const PERIODS: readonly { value: RunPeriod; label: string; text: string }[] = [
  { value: 'all', label: 'Todo', text: '' },
  { value: '7', label: '7 d', text: 'últimos 7 días' },
  { value: '30', label: '30 d', text: 'últimos 30 días' },
  { value: '90', label: '90 d', text: 'últimos 90 días' },
  { value: '365', label: 'Año', text: 'último año' },
];
/** [mínimo, máximo) en km */
export const DISTS: readonly { value: RunDist; label: string; text: string; km: readonly [number, number] }[] = [
  { value: 'all', label: 'Todas', text: '', km: [0, Infinity] },
  { value: 'short', label: '<3', text: 'menos de 3 km', km: [0, 3] },
  { value: 'mid', label: '3–5', text: '3 a 5 km', km: [3, 5] },
  { value: 'long', label: '5–10', text: '5 a 10 km', km: [5, 10] },
  { value: 'xl', label: '10+', text: '10 km o más', km: [10, Infinity] },
];
export const KINDS: readonly { value: RunKind; label: string; text: string }[] = [
  { value: 'all', label: 'Todas', text: '' },
  { value: 'gps', label: 'GPS', text: 'GPS' },
  { value: 'manual', label: 'Manual', text: 'manuales' },
  { value: 'intervals', label: 'Intervalos', text: 'intervalos' },
  { value: 'test', label: 'Pruebas', text: 'pruebas' },
];
export const SORTS: readonly { value: RunSort; label: string }[] = [
  { value: 'new', label: 'Nuevas' },
  { value: 'old', label: 'Viejas' },
  { value: 'dist', label: 'Largas' },
  { value: 'pace', label: 'Rápidas' },
];

const pick = <T extends string>(list: readonly { value: T }[], v: unknown, def: T): T => list.find((o) => o.value === v)?.value ?? def;

export function parseFilter(raw: unknown): RunFilter {
  const r = (raw ?? {}) as Partial<Record<keyof RunFilter, unknown>>;
  const tags = Array.isArray(r.tags) ? RUN_TAGS.map((t) => t.id).filter((id) => (r.tags as unknown[]).includes(id)) : [];
  return {
    period: pick(PERIODS, r.period, 'all'),
    dist: pick(DISTS, r.dist, 'all'),
    kind: pick(KINDS, r.kind, 'all'),
    tags,
    q: typeof r.q === 'string' ? r.q.slice(0, Q_MAX) : '',
    sort: pick(SORTS, r.sort, 'new'),
  };
}

/** Cuántos filtros recortan la lista (el orden no cuenta). */
export const activeCount = (f: RunFilter) => (f.period !== 'all' ? 1 : 0) + (f.dist !== 'all' ? 1 : 0) + (f.kind !== 'all' ? 1 : 0) + (f.tags.length ? 1 : 0) + (f.q.trim() ? 1 : 0);

/** Minúsculas y sin tildes, para buscar «salida rapida» y encontrar «Salida rápida». */
export const fold = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();

export function kindOf(r: RunRecord): Exclude<RunKind, 'all'> {
  if (r.test) return 'test';
  if (r.intervals) return 'intervals';
  return r.source === 'manual' ? 'manual' : 'gps';
}

/** Etiquetas: dentro de un grupo alcanza con una (asfalto o tierra); entre grupos tienen que estar todas (asfalto y lluvia). */
function tagsMatch(have: readonly RunTag[] | undefined, want: readonly RunTag[]): boolean {
  if (!want.length) return true;
  const groups = new Map<string, RunTag[]>();
  for (const t of want) {
    const g = RUN_TAGS.find((x) => x.id === t)!.group;
    groups.set(g, [...(groups.get(g) ?? []), t]);
  }
  return [...groups.values()].every((ids) => ids.some((id) => have?.includes(id)));
}

export function matches(r: RunRecord, f: RunFilter, today: DayKey): boolean {
  if (f.period !== 'all' && r.date < addDays(today, -(Number(f.period) - 1))) return false;
  const [lo, hi] = DISTS.find((d) => d.value === f.dist)!.km;
  const km = r.distanceM / 1000;
  if (km < lo || km >= hi) return false;
  if (f.kind !== 'all' && kindOf(r) !== f.kind) return false;
  if (!tagsMatch(r.tags, f.tags)) return false;
  const q = fold(f.q);
  if (q && !fold(r.note ?? '').includes(q)) return false;
  return true;
}

const BY: Record<RunSort, (a: RunRecord, b: RunRecord) => number> = {
  new: (a, b) => b.startedAt - a.startedAt,
  old: (a, b) => a.startedAt - b.startedAt,
  dist: (a, b) => b.distanceM - a.distanceM || b.startedAt - a.startedAt,
  // sin ritmo (carrera de 0 km) al fondo
  pace: (a, b) => (a.avgPaceS ?? Infinity) - (b.avgPaceS ?? Infinity) || b.startedAt - a.startedAt,
};

/** Carreras que pasan el filtro, ya en el orden pedido (para mostrar tal cual). */
export function applyFilter(runs: readonly RunRecord[], f: RunFilter, today: DayKey): RunRecord[] {
  return runs.filter((r) => matches(r, f, today)).sort(BY[f.sort]);
}

export interface FilterTotals {
  count: number;
  km: number;
  ms: number;
  /** ritmo medio ponderado (s/km): tiempo total / km totales */
  paceS: number | null;
}

export function totals(runs: readonly RunRecord[]): FilterTotals {
  let m = 0;
  let ms = 0;
  for (const r of runs) {
    m += r.distanceM;
    ms += r.durationMs;
  }
  return { count: runs.length, km: m / 1000, ms, paceS: m >= 100 ? Math.round(ms / 1000 / (m / 1000)) : null };
}

/** «últimos 30 días · 5 a 10 km · GPS · Asfalto/Tierra · «cerro»». Vacío sin filtros. */
export function filterText(f: RunFilter): string {
  const parts = [PERIODS.find((p) => p.value === f.period)!.text, DISTS.find((d) => d.value === f.dist)!.text, KINDS.find((k) => k.value === f.kind)!.text];
  if (f.tags.length) parts.push(f.tags.map((t) => RUN_TAGS.find((x) => x.id === t)!.label).join('/'));
  if (f.q.trim()) parts.push(`«${f.q.trim()}»`);
  return parts.filter(Boolean).join(' · ');
}
