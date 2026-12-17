import type { RefObject } from 'react';
import { useWidth } from '@/core/device/useWidth';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';

/**
 * Escala de interfaz para gráficos: dibujan en px lógicos (tamaño a 100 %) y el SVG entero se agranda
 * con viewBox, así texto, márgenes, trazos y alto crecen juntos y nada se encima a 130 %.
 */
export function useUiScale(): number {
  return useStore(settingsStore).uiScale / 100;
}

/** Ancho lógico del contenedor (px medidos ÷ escala) y el factor de escala. */
export function useChartWidth<T extends HTMLElement>(): [RefObject<T | null>, number, number] {
  const [ref, px] = useWidth<T>();
  const k = useUiScale();
  return [ref, px / k, k];
}

/** Atributos del <svg>: dibuja en w×h lógicos y ocupa w·k × h·k en pantalla. */
export function svgBox(w: number, h: number, k: number) {
  return { width: w * k, height: h * k, viewBox: `0 0 ${w} ${h}` };
}

/** Coordenadas del puntero relativas al SVG, en unidades de dibujo. */
export function localPoint(e: { clientX: number; clientY: number; currentTarget: SVGElement }, k: number) {
  const r = e.currentTarget.ownerSVGElement?.getBoundingClientRect();
  return r ? { x: (e.clientX - r.left) / k, y: (e.clientY - r.top) / k } : null;
}
