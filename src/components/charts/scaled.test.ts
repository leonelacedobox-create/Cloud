import { describe, expect, it } from 'vitest';
import { localPoint, svgBox } from './scaled';

describe('gráficos escalados', () => {
  it('dibuja en px lógicos y ocupa w·k × h·k', () => {
    expect(svgBox(250, 184, 1.3)).toEqual({ width: 325, height: 239.20000000000002, viewBox: '0 0 250 184' });
    expect(svgBox(324, 184, 1)).toEqual({ width: 324, height: 184, viewBox: '0 0 324 184' });
  });
  it('lleva el puntero a unidades de dibujo', () => {
    const svg = { getBoundingClientRect: () => ({ left: 20, top: 100 }) };
    const e = { clientX: 150, clientY: 230, currentTarget: { ownerSVGElement: svg } as unknown as SVGElement };
    expect(localPoint(e, 1.3)).toEqual({ x: 100, y: 100 });
    expect(localPoint(e, 1)).toEqual({ x: 130, y: 130 });
    expect(localPoint({ ...e, currentTarget: { ownerSVGElement: null } as unknown as SVGElement }, 1)).toBeNull();
  });
});
