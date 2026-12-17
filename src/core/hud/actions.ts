/** Accesos rápidos del HUD: ids, validación y selección (lógica pura). */
export const STATIC_ACTIONS = ['water250', 'water500', 'weight', 'run', 'craving', 'focus'] as const;
export type StaticAction = (typeof STATIC_ACTIONS)[number];
export type HudActionId = StaticAction | `food:${string}`;

export const HUD_MAX = 4;
export const DEFAULT_HUD: readonly HudActionId[] = ['water250', 'weight', 'run', 'focus'];

const FOOD_RE = /^food:[\w-]{1,40}$/;
export const isHudActionId = (v: unknown): v is HudActionId =>
  typeof v === 'string' && ((STATIC_ACTIONS as readonly string[]).includes(v) || FOOD_RE.test(v));

export const foodAction = (id: string): HudActionId => `food:${id}`;
export const foodIdOf = (a: HudActionId): string | null => (a.startsWith('food:') ? a.slice(5) : null);

/** Lista guardada → válida, sin repetidos, con tope. Lo que no es lista vuelve al default. */
export function parseHudActions(v: unknown): HudActionId[] {
  if (!Array.isArray(v)) return [...DEFAULT_HUD];
  return [...new Set(v.filter(isHudActionId))].slice(0, HUD_MAX);
}

/** Agrega al final o quita; si ya hay HUD_MAX, no agrega. */
export function toggleHudAction(list: readonly HudActionId[], id: HudActionId, max = HUD_MAX): HudActionId[] {
  if (list.includes(id)) return list.filter((x) => x !== id);
  return list.length >= max ? [...list] : [...list, id];
}
