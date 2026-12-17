import { useState, type KeyboardEvent, type PointerEvent } from 'react';
import { nearestIndex } from '@/core/chart/scale';

/**
 * Selección por X compartida por los gráficos: puntero (tap/arrastre) busca el punto más cercano,
 * teclado recorre con flechas/Inicio/Fin y Esc limpia.
 */
export function useCrosshair(xs: readonly number[]) {
  const [sel, setSel] = useState<number | null>(null);
  const valid = sel !== null && sel < xs.length ? sel : null;

  const choose = (px: number) => {
    const i = nearestIndex(xs, px);
    setSel(i < 0 ? null : i);
  };
  const onPointer = (e: PointerEvent<SVGRectElement>) => {
    const r = e.currentTarget.ownerSVGElement?.getBoundingClientRect();
    if (r) choose(e.clientX - r.left);
  };
  const onKeyDown = (e: KeyboardEvent<SVGSVGElement>) => {
    if (!xs.length) return;
    if (e.key === 'Escape') return setSel(null);
    const cur = valid ?? xs.length - 1;
    const next = e.key === 'ArrowLeft' ? cur - 1 : e.key === 'ArrowRight' ? cur + 1 : e.key === 'Home' ? 0 : e.key === 'End' ? xs.length - 1 : null;
    if (next === null) return;
    e.preventDefault();
    setSel(Math.min(xs.length - 1, Math.max(0, next)));
  };

  return {
    sel: valid,
    clear: () => setSel(null),
    svgProps: {
      tabIndex: 0,
      onKeyDown,
      onFocus: () => valid === null && xs.length > 0 && setSel(xs.length - 1),
      onBlur: () => setSel(null),
    },
    captureProps: {
      onPointerDown: onPointer,
      onPointerMove: onPointer,
      onPointerLeave: (e: PointerEvent<SVGRectElement>) => e.pointerType === 'mouse' && setSel(null),
    },
  };
}
