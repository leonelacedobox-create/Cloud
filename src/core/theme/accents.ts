import type { Theme } from './themes';

/**
 * Acento: el color de marca (navegación, botón primario, selectores, foco) elegido aparte del tema.
 * «Del tema» deja el del tema. Ninguno pisa rojo (déficit), verde (meta) ni ámbar (métrica activa) salvo el propio ámbar.
 */
export const ACCENTS = [
  { id: 'theme', label: 'Del tema', hex: null },
  { id: 'cian', label: 'Cian HUD', hex: '#00e5ff' },
  { id: 'violeta', label: 'Violeta', hex: '#b48cff' },
  { id: 'magenta', label: 'Magenta', hex: '#ff4fd8' },
  { id: 'blanco', label: 'Blanco', hex: '#f2f2f2' },
  { id: 'ambar', label: 'Ámbar', hex: '#ffb800' },
] as const satisfies readonly { id: string; label: string; hex: string | null }[];

export type AccentId = (typeof ACCENTS)[number]['id'];
export const isAccentId = (v: unknown): v is AccentId => ACCENTS.some((a) => a.id === v);

/** El tema con la marca del acento (si no es «del tema»). */
export function withAccent(t: Theme, id: AccentId): Theme {
  const hex = ACCENTS.find((a) => a.id === id)?.hex ?? null;
  return hex ? { ...t, brand: hex } : t;
}
