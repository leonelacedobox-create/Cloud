/**
 * Temas: cambian el color de marca (navegación, botón primario, selectores, foco) y el tinte de
 * paneles y bordes. Nunca tocan los colores con significado: rojo = déficit, verde = meta,
 * ámbar = métrica activa. Esta lista es la única fuente; el CSS solo trae los valores del táctico.
 */
export interface Theme {
  id: string;
  label: string;
  hint: string;
  brand: string;
  panel: string;
  line: string;
}

export const THEMES = [
  { id: 'tactico', label: 'Táctico', hint: 'Negro / ámbar', brand: '#ffb800', panel: '#111111', line: '#222222' },
  { id: 'sangre', label: 'Rojo sangre', hint: 'Negro / carmesí', brand: '#ff2d6f', panel: '#140809', line: '#2e1216' },
  { id: 'verde', label: 'Verde táctico', hint: 'Negro / oliva', brand: '#8fbf3f', panel: '#0a120c', line: '#1b2b1f' },
  { id: 'minimal', label: 'Blanco minimal', hint: 'Negro / blanco', brand: '#f2f2f2', panel: '#0e0e0e', line: '#2a2a2a' },
] as const satisfies readonly Theme[];

export type ThemeId = (typeof THEMES)[number]['id'];
export const DEFAULT_THEME: ThemeId = 'tactico';

export const isThemeId = (v: unknown): v is ThemeId => THEMES.some((t) => t.id === v);
export const themeOf = (id: ThemeId): Theme => THEMES.find((t) => t.id === id) ?? THEMES[0];

/** Escala de interfaz: tamaño de letra raíz (todo el layout está en rem). */
export const UI_SCALES = [100, 115, 130] as const;
export type UiScale = (typeof UI_SCALES)[number];
export const isUiScale = (v: unknown): v is UiScale => UI_SCALES.includes(v as UiScale);

/**
 * Letra: piso de tamaño para el texto chico (rótulos de 9–11 px), aparte de la escala general.
 * Grande: nada por debajo de 11 px; extra grande: nada por debajo de 12 px y el texto chico a 14 px.
 */
export const TEXT_SIZES = [
  { value: 'normal', label: 'Normal', min: 9 },
  { value: 'grande', label: 'Grande', min: 11 },
  { value: 'extra', label: 'Extra grande', min: 12 },
] as const;
export type TextSize = (typeof TEXT_SIZES)[number]['value'];
export const isTextSize = (v: unknown): v is TextSize => TEXT_SIZES.some((t) => t.value === v);

/** Variables CSS que fija cada tema (las mismas que define @theme en index.css). */
export const themeVars = (t: Theme): Record<string, string> => ({
  '--color-brand': t.brand,
  '--color-panel': t.panel,
  '--color-line': t.line,
});
