export type KeyStyle = 'real' | 'ideal' | 'target' | 'trend' | 'dot' | 'forecast';

const STROKE: Record<Exclude<KeyStyle, 'dot'>, { color: string; dash?: string; w: number }> = {
  real: { color: 'var(--color-active)', w: 2 },
  ideal: { color: 'var(--color-dim)', dash: '4 3', w: 2 },
  target: { color: 'var(--color-ok)', w: 1 },
  trend: { color: 'var(--color-ink)', w: 2 },
  forecast: { color: 'var(--color-active)', dash: '2 3', w: 2 },
};

/** Clave de línea (no caja): replica el trazo de la serie. `dot` = marcador de punto. */
export function LineKey({ kind, width = 16 }: { kind: KeyStyle; width?: number }) {
  if (kind === 'dot')
    return (
      <svg width={10} height={10} aria-hidden="true" className="shrink-0">
        <circle cx={5} cy={5} r={4} fill="var(--color-active)" />
      </svg>
    );
  const s = STROKE[kind];
  return (
    <svg width={width} height={6} aria-hidden="true" className="shrink-0">
      <line x1={0} x2={width} y1={3} y2={3} stroke={s.color} strokeWidth={s.w} strokeDasharray={s.dash} />
    </svg>
  );
}
