import { contrast } from './contrast';
import type { Theme } from './themes';

/**
 * Modo de visión: se apila sobre el tema. «Solar» es para correr a pleno sol: texto blanco puro, grises
 * mucho más claros, bordes que se ven y la letra más chica un poco más grande. Los colores con significado
 * (rojo, verde, ámbar) no cambian de tono: solo se aclaran si hace falta para el contraste.
 */
export type VisionMode = 'normal' | 'solar' | 'night';

export const VISION_MODES: readonly { value: VisionMode; label: string; hint: string }[] = [
  { value: 'normal', label: 'Normal', hint: 'Interior y sombra' },
  { value: 'solar', label: 'Solar', hint: 'Sol directo: contraste máximo' },
  { value: 'night', label: 'Nocturno', hint: 'Brillo mínimo: no encandila' },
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
  if (mode === 'night') {
    // todo más oscuro (menos luz en la cara a la noche) pero el texto sigue en AA y cada color conserva su tono
    return {
      '--color-brand': liftTo(scale(theme.brand, 0.78), '#050505', 4.5),
      '--color-panel': '#050505',
      '--color-line': '#1e1e1e',
      '--color-ink': '#a8a8a8',
      '--color-dim': '#7c7c7c',
      '--color-mute': '#4a4a4a',
      '--color-alert': '#e03a3a',
      '--color-ok': '#00b84f',
      '--color-active': '#c08a00',
    };
  }
  return {};
}

/** Oscurece un color multiplicando cada canal. */
export function scale(hex: string, k: number): string {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) as [number, number, number];
  return `#${hex2(r * k)}${hex2(g * k)}${hex2(b * k)}`;
}

const minutes = (hhmm: string) => {
  const [h, m] = hhmm.split(':').map(Number);
  return (h ?? 0) * 60 + (m ?? 0);
};
/** Hasta qué hora dura el nocturno automático. */
export const NIGHT_END = '06:30';
/** Desde una hora antes de acostarse hasta las 6:30. */
export function nightWindow(bedAt: string): { from: string; to: string } {
  const m = (minutes(bedAt) - 60 + 1440) % 1440;
  return { from: `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`, to: NIGHT_END };
}
export function inNightWindow(now: Date, bedAt: string): boolean {
  const { from, to } = nightWindow(bedAt);
  const m = now.getHours() * 60 + now.getMinutes();
  const a = minutes(from);
  const b = minutes(to);
  return a <= b ? m >= a && m < b : m >= a || m < b;
}

/** El modo que se ve: el elegido, salvo que el automático pase a nocturno (solar manda: lo elegiste a propósito). */
export function effectiveVision(mode: VisionMode, nightAuto: boolean, now: Date, bedAt: string): VisionMode {
  if (mode !== 'normal' || !nightAuto) return mode;
  return inNightWindow(now, bedAt) ? 'night' : 'normal';
}

/** Todas las variables que algún modo puede tocar (para volver a las del tema al salir). */
export const VISION_KEYS = ['--color-brand', '--color-panel', '--color-line', '--color-ink', '--color-dim', '--color-mute', '--color-alert', '--color-ok', '--color-active'] as const;
