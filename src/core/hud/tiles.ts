import type { HudModuleId } from './layout';

/** Tablero principal: 4 casillas arriba del HUD, a elección. Cada una lleva a su módulo. */
export type TileId = 'kcal' | 'deviation' | 'weight' | 'left' | 'streak' | 'kmWeek' | 'water' | 'steps' | 'sleep' | 'load' | 'caffeine' | 'daysLeft' | 'pain' | 'fitness';
export const TILE_IDS: readonly TileId[] = ['kcal', 'deviation', 'weight', 'left', 'streak', 'kmWeek', 'water', 'steps', 'sleep', 'load', 'caffeine', 'daysLeft', 'pain', 'fitness'];
export const TILE_SLOTS = 4;
export const DEFAULT_TILES: readonly TileId[] = ['kcal', 'deviation', 'streak', 'kmWeek'];

export const TILE_LABEL: Record<TileId, string> = {
  kcal: 'Kcal libres',
  deviation: 'Desvío',
  weight: 'Peso',
  left: 'Falta',
  streak: 'Racha',
  kmWeek: 'Km semana',
  water: 'Agua',
  steps: 'Pasos',
  sleep: 'Sueño',
  load: 'Carga',
  caffeine: 'Cafeína',
  daysLeft: 'Días',
  pain: 'Dolor',
  fitness: 'Índice físico',
};

/** Módulo al que salta cada casilla (null: tarjeta fija de misión). */
export const TILE_MODULE: Record<TileId, HudModuleId | null> = {
  kcal: 'budget',
  deviation: 'deviation',
  weight: 'weighin',
  left: 'projection',
  streak: 'streak',
  kmWeek: 'plan',
  water: 'hydration',
  steps: 'steps',
  sleep: 'sleep',
  load: 'load',
  caffeine: 'caffeine',
  daysLeft: null,
  pain: 'pain',
  fitness: 'fitness',
};

export const isTileId = (v: unknown): v is TileId => typeof v === 'string' && (TILE_IDS as readonly string[]).includes(v);

/** 4 casillas distintas y válidas; lo que falte se completa con las de fábrica que no estén. */
export function parseTiles(v: unknown): TileId[] {
  const out: TileId[] = [];
  if (Array.isArray(v)) for (const x of v) if (isTileId(x) && !out.includes(x) && out.length < TILE_SLOTS) out.push(x);
  for (const d of [...DEFAULT_TILES, ...TILE_IDS]) if (out.length < TILE_SLOTS && !out.includes(d)) out.push(d);
  return out;
}

/** Cambia la casilla `slot` por `id`; si `id` ya estaba en otra, se intercambian. */
export function setTile(tiles: readonly TileId[], slot: number, id: TileId): TileId[] {
  const out = [...tiles];
  const at = out.indexOf(id);
  if (at === slot) return out;
  if (at >= 0) out[at] = out[slot]!;
  out[slot] = id;
  return out;
}
