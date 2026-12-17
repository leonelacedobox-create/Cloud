/** Insignia: chevrones (1–4) y estrellas (rangos superiores). Recluta = barra vacía. */
export function RankInsignia({ index, size = 44, max = false }: { index: number; size?: number; max?: boolean }) {
  const chevrons = Math.min(index, 4);
  const stars = Math.max(0, index - 4);
  const color = max ? 'var(--color-ok)' : 'var(--color-active)';
  const h = 56;
  return (
    <svg viewBox={`0 0 48 ${h}`} width={size} height={(size * h) / 48} aria-hidden="true">
      {index === 0 && <rect x={8} y={24} width={32} height={8} fill="none" stroke="var(--color-mute)" strokeWidth={2} />}
      {Array.from({ length: stars }, (_, i) => {
        const cx = stars === 1 ? 24 : 10 + (i * 28) / (stars - 1);
        return <Star key={`s${i}`} cx={cx} cy={8} r={6} fill={color} />;
      })}
      {Array.from({ length: chevrons }, (_, i) => {
        const y = (stars ? 18 : 8) + i * 9;
        return <path key={`c${i}`} d={`M6 ${y + 8}L24 ${y}L42 ${y + 8}`} fill="none" stroke={color} strokeWidth={4} strokeLinejoin="miter" />;
      })}
    </svg>
  );
}

function Star({ cx, cy, r, fill }: { cx: number; cy: number; r: number; fill: string }) {
  const pts = Array.from({ length: 10 }, (_, i) => {
    const a = -Math.PI / 2 + (i * Math.PI) / 5;
    const rr = i % 2 ? r * 0.45 : r;
    return `${(cx + rr * Math.cos(a)).toFixed(2)},${(cy + rr * Math.sin(a)).toFixed(2)}`;
  }).join(' ');
  return <polygon points={pts} fill={fill} />;
}
