import { contrast } from './contrast';
import type { Theme } from './themes';

/**
 * Modo de visión: se apila sobre el tema. «Solar» es para correr a pleno sol: texto blanco puro, grises
 * mucho más claros, bordes que se ven y la letra más chica un poco más grande. Los colores con significado
 * (rojo, verde, ámbar) no cambian de tono: solo se aclaran si hace falta para el contraste.
 */
export type VisionMode = 'normal' | 'solar';

export const VISION_MODES: readonly { value: VisionMode; label: string; hint: string }[] = [
  { value: 'normal', label: 'Normal', hint: 'Interior y sombra' },
  { value: 'solar', label: 'Solar', hint: 'Sol directo: contraste máximo' },
];
export const isVisionMode = (v: unknown): v is VisionMode => VISION_MODES.some((m) => m.value === v);

const hex2 = (n: number) => Math.round(n).toString(16).padStart(2, '0');
/** Aclara un color hacia blanco (de a 4 %) hasta llegar al contraste pedido sobre el fondo. */
export function liftTo(hex: string, bg: string, min: number): string {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) as [number, number, number];
  for (let k = 0; k <= 1.0001; k += 0.04) {
    const c = `#${hex2(r + (255 - r) * k)}${hex2(g + (255 - g) * k)}${hex2(b + (255 - b) * k)}`;
    if (contrast(c, bg) >= min) return c;
  }
  return '#ffffff';
}

/** Variables que el modo pisa sobre las del tema (vacío = las del tema). */
export function visionVars(mode: VisionMode, theme: Theme): Record<string, string> {
  if (mode === 'solar') {
    return {
      '--color-brand': liftTo(theme.brand, '#000000', 6),
      '--color-panel': '#000000',
      '--color-line': '#7a7a7a',
      '--color-ink': '#ffffff',
      '--color-dim': '#d6d6d6',
      '--color-mute': '#a3a3a3',
      '--color-alert': '#ff4a4a',
    };
  }
  return {};
}

/** Todas las variables que algún modo puede tocar (para volver a las del tema al salir). */
export const VISION_KEYS = ['--color-brand', '--color-panel', '--color-line', '--color-ink', '--color-dim', '--color-mute', '--color-alert'] as const;
