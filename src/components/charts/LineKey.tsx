export type KeyStyle = 'real' | 'ideal' | 'target';

const STROKE: Record<KeyStyle, { color: string; dash?: string; w: number }> = {
  real: { color: 'var(--color-active)', w: 2 },
  ideal: { color: 'var(--color-dim)', dash: '4 3', w: 2 },
  target: { color: 'var(--color-ok)', w: 1 },
};

/** Clave de línea (no caja): replica el trazo de la serie. */
export function LineKey({ kind, width = 16 }: { kind: KeyStyle; width?: number }) {
  const s = STROKE[kind];
  return (
    <svg width={width} height={6} aria-hidden="true" className="shrink-0">
      <line x1={0} x2={width} y1={3} y2={3} stroke={s.color} strokeWidth={s.w} strokeDasharray={s.dash} />
    </svg>
  );
}
