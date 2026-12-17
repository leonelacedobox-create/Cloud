/**
 * Frases propias del operador: se suman (o reemplazan) a las del sistema en el banner de misión, en el protocolo
 * de antojo y en la voz de la carrera. Lógica pura: validación, marcadores, pool y relleno.
 */
export const PHRASE_KINDS = ['behind', 'ahead', 'on', 'craving', 'slow', 'fast', 'goal'] as const;
export type PhraseKind = (typeof PHRASE_KINDS)[number];

export const KIND_LABEL: Record<PhraseKind, string> = {
  behind: 'Atraso',
  ahead: 'Ventaja',
  on: 'Clavado',
  craving: 'Antojo',
  slow: 'Lento',
  fast: 'Rápido',
  goal: 'Meta',
};

/** Dónde aparece cada categoría. */
export type PhraseGroup = 'banner' | 'antojo' | 'voz';
export const PHRASE_GROUPS: readonly { id: PhraseGroup; label: string; kinds: readonly PhraseKind[] }[] = [
  { id: 'banner', label: 'Banner', kinds: ['behind', 'ahead', 'on'] },
  { id: 'antojo', label: 'Antojo', kinds: ['craving'] },
  { id: 'voz', label: 'Voz carrera', kinds: ['slow', 'fast', 'goal'] },
];
export const groupOf = (k: PhraseKind): PhraseGroup => PHRASE_GROUPS.find((g) => g.kinds.includes(k))!.id;

export const KIND_HINT: Record<PhraseKind, string> = {
  behind: '{kg} = kg de atraso · {km} = km para quemarlos',
  ahead: '{kg} = kg de ventaja · {km} = km equivalentes',
  on: 'Cuando vas clavado en la curva',
  craving: 'Rota cada 30 s durante el protocolo',
  slow: 'Al cerrar un km más lento que tu promedio · {seg} = segundos de más',
  fast: 'Al cerrar un km más rápido que tu promedio · {seg} = segundos de menos',
  goal: 'Al liquidar la meta de la carrera',
};

/** Marcadores válidos por categoría (se reemplazan por números reales). */
export const KIND_MARKERS: Record<PhraseKind, readonly string[]> = {
  behind: ['kg', 'km'],
  ahead: ['kg', 'km'],
  on: [],
  craving: [],
  slow: ['seg'],
  fast: ['seg'],
  goal: [],
};

/** Valores de ejemplo para la vista previa. */
export const SAMPLE_VALUES: Record<string, string> = { kg: '1.4', km: '14', seg: '18' };

export const PHRASE_MIN = 3;
export const PHRASE_MAX = 140;
export const PHRASES_PER_KIND = 20;
export const MOTTO_MAX = 24;

export type PhraseMode = 'mix' | 'mine';

export interface PhrasesState {
  mine: Record<PhraseKind, string[]>;
  /** frases del sistema silenciadas (texto exacto) */
  off: string[];
  /** mix = las mías + las del sistema; mine = solo las mías (si hay alguna en esa categoría) */
  mode: PhraseMode;
  /** reemplaza «SIN EXCUSAS.» en las tarjetas compartibles; vacío = el del sistema */
  motto: string;
}

export const EMPTY_PHRASES: PhrasesState = { mine: { behind: [], ahead: [], on: [], craving: [], slow: [], fast: [], goal: [] }, off: [], mode: 'mix', motto: '' };
export const OFF_MAX = 200;

const clean = (s: string) => s.replace(/\s+/g, ' ').trim();

export type PhraseCheck = { ok: true; text: string } | { ok: false; error: string };

/** Marcadores `{x}` que aparecen en el texto, sin repetir. */
export const markersIn = (text: string) => [...new Set([...text.matchAll(/\{([^{}\s]*)\}/g)].map((m) => m[1]!))];

/** `allowed` = marcadores válidos de la categoría (sin pasarlo no se revisan). */
export function checkPhrase(raw: string, existing: readonly string[], allowed?: readonly string[]): PhraseCheck {
  const text = clean(raw);
  if (text.length < PHRASE_MIN) return { ok: false, error: 'Muy corta.' };
  if (text.length > PHRASE_MAX) return { ok: false, error: `Máximo ${PHRASE_MAX} caracteres.` };
  if (allowed) {
    const bad = markersIn(text).filter((m) => !allowed.includes(m));
    if (bad.length)
      return { ok: false, error: allowed.length ? `Marcador desconocido: {${bad[0]}}. Acá ${allowed.length === 1 ? 'vale' : 'valen'} ${allowed.map((a) => `{${a}}`).join(' y ')}.` : `Esta categoría no lleva marcadores: sacá {${bad[0]}}.` };
  }
  if (existing.some((e) => e.toLowerCase() === text.toLowerCase())) return { ok: false, error: 'Ya la tenés.' };
  if (existing.length >= PHRASES_PER_KIND) return { ok: false, error: `Máximo ${PHRASES_PER_KIND} por categoría.` };
  return { ok: true, text };
}

/** Reemplaza los marcadores conocidos; los que no tienen valor quedan como están. */
export const fillPhrase = (t: string, vals: Record<string, string>) => t.replace(/\{([^{}\s]*)\}/g, (m, k: string) => vals[k] ?? m);

/** Elige una frase de forma estable para un número (km, día…). */
export const pickPhrase = (pool: readonly string[], n: number) => pool[(((Math.floor(n) % pool.length) + pool.length) % pool.length)] ?? '';

export const cleanMotto = (raw: string) => clean(raw).slice(0, MOTTO_MAX).toUpperCase();

/**
 * Banco efectivo de una categoría: sin las del sistema silenciadas. Con «solo las mías» y ninguna propia, quedan
 * las del sistema. Nunca vacío: si se silenció todo y no hay propias, vuelven todas las del sistema.
 */
export function poolOf(system: readonly string[], mine: readonly string[], mode: PhraseMode, off: readonly string[] = []): readonly string[] {
  const sys = off.length ? system.filter((p) => !off.includes(p)) : system;
  if (mine.length === 0) return sys.length ? sys : system;
  return mode === 'mine' ? mine : [...sys, ...mine];
}

export function parsePhrases(d: unknown): PhrasesState | null {
  if (!d || typeof d !== 'object') return null;
  const r = d as { mine?: unknown; off?: unknown; mode?: unknown; motto?: unknown };
  const m = (r.mine && typeof r.mine === 'object' ? r.mine : {}) as Record<string, unknown>;
  const mine = { ...EMPTY_PHRASES.mine };
  for (const k of PHRASE_KINDS) {
    const list = Array.isArray(m[k]) ? (m[k] as unknown[]) : [];
    mine[k] = list.filter((s): s is string => typeof s === 'string').map(clean).filter((s) => s.length >= PHRASE_MIN && s.length <= PHRASE_MAX).slice(0, PHRASES_PER_KIND);
  }
  const off = Array.isArray(r.off) ? [...new Set((r.off as unknown[]).filter((s): s is string => typeof s === 'string' && s.length > 0 && s.length <= PHRASE_MAX))].slice(0, OFF_MAX) : [];
  return { mine, off, mode: r.mode === 'mine' ? 'mine' : 'mix', motto: typeof r.motto === 'string' ? cleanMotto(r.motto) : '' };
}
