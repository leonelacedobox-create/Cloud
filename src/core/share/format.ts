/** Formatos de tarjeta (módulo liviano: lo usan los ajustes sin arrastrar el dibujo de las tarjetas). */
export type CardFormat = 'post' | 'story';
export const CARD_FORMATS: readonly { value: CardFormat; label: string }[] = [
  { value: 'post', label: 'Post 4:5' },
  { value: 'story', label: 'Historia 9:16' },
];
export const isCardFormat = (v: unknown): v is CardFormat => v === 'post' || v === 'story';
