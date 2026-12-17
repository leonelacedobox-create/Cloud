/**
 * Frases propias del operador: se suman (o reemplazan) a las del sistema en el banner de misión
 * y en el protocolo de antojo. Lógica pura: validación, pool y relleno de marcadores.
 */
export const PHRASE_KINDS = ['behind', 'ahead', 'on', 'craving'] as const;
export type PhraseKind = (typeof PHRASE_KINDS)[number];

export const KIND_LABEL: Record<PhraseKind, string> = {
  behind: 'Atraso',
  ahead: 'Ventaja',
  on: 'Clavado',
  craving: 'Antojo',
};

/** Marcadores que se reemplazan por números reales (solo tienen sentido en atraso/ventaja). */
export const KIND_HINT: Record<PhraseKind, string> = {
  behind: '{kg} = kg de atraso · {km} = km para quemarlos',
  ahead: '{kg} = kg de ventaja · {km} = km equivalentes',
  on: 'Cuando vas clavado en la curva',
  craving: 'Rota cada 30 s durante el protocolo',
};

export const PHRASE_MIN = 3;
export const PHRASE_MAX = 140;
export const PHRASES_PER_KIND = 20;
export const MOTTO_MAX = 24;

export type PhraseMode = 'mix' | 'mine';

export interface PhrasesState {
  mine: Record<PhraseKind, string[]>;
  /** mix = las mías + las del sistema; mine = solo las mías (si hay alguna en esa categoría) */
  mode: PhraseMode;
  /** reemplaza «SIN EXCUSAS.» en las tarjetas compartibles; vacío = el del sistema */
  motto: string;
}

export const EMPTY_PHRASES: PhrasesState = { mine: { behind: [], ahead: [], on: [], craving: [] }, mode: 'mix', motto: '' };

const clean = (s: string) => s.replace(/\s+/g, ' ').trim();

export type PhraseCheck = { ok: true; text: string } | { ok: false; error: string };

export function checkPhrase(raw: string, existing: readonly string[]): PhraseCheck {
  const text = clean(raw);
  if (text.length < PHRASE_MIN) return { ok: false, error: 'Muy corta.' };
  if (text.length > PHRASE_MAX) return { ok: false, error: `Máximo ${PHRASE_MAX} caracteres.` };
  if (existing.some((e) => e.toLowerCase() === text.toLowerCase())) return { ok: false, error: 'Ya la tenés.' };
  if (existing.length >= PHRASES_PER_KIND) return { ok: false, error: `Máximo ${PHRASES_PER_KIND} por categoría.` };
  return { ok: true, text };
}

export const cleanMotto = (raw: string) => clean(raw).slice(0, MOTTO_MAX).toUpperCase();

/** Banco efectivo de una categoría. Con «solo las mías» y ninguna propia, quedan las del sistema. */
export function poolOf(system: readonly string[], mine: readonly string[], mode: PhraseMode): readonly string[] {
  if (mine.length === 0) return system;
  return mode === 'mine' ? mine : [...system, ...mine];
}

export function parsePhrases(d: unknown): PhrasesState | null {
  if (!d || typeof d !== 'object') return null;
  const r = d as { mine?: unknown; mode?: unknown; motto?: unknown };
  const m = (r.mine && typeof r.mine === 'object' ? r.mine : {}) as Record<string, unknown>;
  const mine = { ...EMPTY_PHRASES.mine };
  for (const k of PHRASE_KINDS) {
    const list = Array.isArray(m[k]) ? (m[k] as unknown[]) : [];
    mine[k] = list.filter((s): s is string => typeof s === 'string').map(clean).filter((s) => s.length >= PHRASE_MIN && s.length <= PHRASE_MAX).slice(0, PHRASES_PER_KIND);
  }
  return { mine, mode: r.mode === 'mine' ? 'mine' : 'mix', motto: typeof r.motto === 'string' ? cleanMotto(r.motto) : '' };
}
