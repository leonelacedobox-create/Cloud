import { useRef, useState, type FocusEvent, type KeyboardEvent, type PointerEvent } from 'react';
import { nearestIndex } from '@/core/chart/scale';
import { localPoint, useUiScale } from './scaled';

/**
 * Selección por X compartida por los gráficos: puntero (tap/arrastre) busca el punto más cercano,
 * teclado recorre con flechas/Inicio/Fin y Esc limpia.
 */
export function useCrosshair(xs: readonly number[]) {
  const [sel, setSel] = useState<number | null>(null);
  const k = useUiScale();
  const valid = sel !== null && sel < xs.length ? sel : null;
  const keep = useKeepOnBlur(() => setSel(null));

  const choose = (px: number) => {
    const i = nearestIndex(xs, px);
    setSel(i < 0 ? null : i);
  };
  const onPointer = (e: PointerEvent<SVGRectElement>) => {
    const pt = localPoint(e, k);
    if (pt) choose(pt.x);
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
      onBlur: keep.onBlur,
    },
    /** va en el contenedor de gráfico + tooltip */
    wrapProps: keep.wrapProps,
    captureProps: {
      onPointerDown: onPointer,
      onPointerMove: onPointer,
      onPointerLeave: (e: PointerEvent<SVGRectElement>) => e.pointerType === 'mouse' && setSel(null),
    },
  };
}

/**
 * El blur del SVG borra la selección, salvo que el foco/toque vaya al propio tooltip
 * (botón «Ver carrera»): sin esto, el tooltip se desmonta antes de que llegue el click.
 * pointerdown (captura) ocurre antes que el blur en todos los navegadores.
 */
export function useKeepOnBlur(clear: () => void) {
  const pressing = useRef(false);
  return {
    wrapProps: {
      onPointerDownCapture: () => {
        pressing.current = true;
        setTimeout(() => (pressing.current = false), 0);
      },
    },
    onBlur: (e: FocusEvent<SVGSVGElement>) => {
      const wrap = e.currentTarget.parentElement;
      if (pressing.current || (e.relatedTarget instanceof Node && wrap?.contains(e.relatedTarget))) return;
      clear();
    },
  };
}
