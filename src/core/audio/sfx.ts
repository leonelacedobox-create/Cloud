import type { Tone } from './beep';

/** Tipos de respuesta táctil/sonora de la interfaz. */
export type Sfx = 'tap' | 'confirm' | 'success' | 'alert' | 'error';

export const SFX_KINDS: readonly Sfx[] = ['tap', 'confirm', 'success', 'alert', 'error'];

/** Sonidos tácticos sintetizados: cortos, secos, sin samples. */
export const SFX: Record<Sfx, readonly Tone[]> = {
  // click de mando: 14 ms, triángulo agudo, casi inaudible
  tap: [{ f: 1800, ms: 14, at: 0, wave: 'triangle', vol: 0.05 }],
  // doble ascendente
  confirm: [
    { f: 660, ms: 45, at: 0, vol: 0.07 },
    { f: 990, ms: 60, at: 55, vol: 0.07 },
  ],
  // arpegio mayor: objetivo cumplido
  success: [
    { f: 523, ms: 60, at: 0, wave: 'triangle', vol: 0.12 },
    { f: 659, ms: 60, at: 70, wave: 'triangle', vol: 0.12 },
    { f: 784, ms: 60, at: 140, wave: 'triangle', vol: 0.12 },
    { f: 1047, ms: 140, at: 210, wave: 'triangle', vol: 0.12 },
  ],
  // sirena corta grave
  alert: [
    { f: 440, to: 330, ms: 140, at: 0, vol: 0.09 },
    { f: 440, to: 330, ms: 140, at: 190, vol: 0.09 },
  ],
  // zumbido descendente: rechazo
  error: [{ f: 220, to: 110, ms: 260, at: 0, wave: 'sawtooth', vol: 0.08 }],
};

/** Patrones de vibración (ms) por tipo. */
export const HAPTIC: Record<Sfx, number | number[]> = {
  tap: 8,
  confirm: 20,
  success: [40, 60, 40, 60, 90],
  alert: [140, 90, 140],
  error: [260],
};

/** Duración total de un sonido (ms). */
export const sfxMs = (k: Sfx): number => Math.max(...SFX[k].map((t) => t.at + t.ms));
