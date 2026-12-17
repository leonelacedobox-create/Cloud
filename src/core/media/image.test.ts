import { describe, expect, it } from 'vitest';
import { dataUrlBytes, fitToBudget } from './image';

/** Codificador falso: bytes ∝ calidad × escala², con el registro de lo que se probó. */
function fake(kbAt1: number) {
  const tried: [number, number][] = [];
  const encodeAt = (q: number, scale: number) => {
    tried.push([q, scale]);
    const bytes = Math.round(kbAt1 * 1024 * q * scale * scale);
    return 'data:image/webp;base64,' + 'A'.repeat(Math.ceil((bytes * 4) / 3));
  };
  return { encodeAt, tried };
}

describe('compresión con tope de bytes', () => {
  it('sin tope o si ya entra: una sola codificación', () => {
    const a = fake(100);
    fitToBudget(a.encodeAt, 0.7);
    expect(a.tried).toEqual([[0.7, 1]]);
    const b = fake(100);
    fitToBudget(b.encodeAt, 0.7, 200 * 1024);
    expect(b.tried).toEqual([[0.7, 1]]);
  });

  it('baja la calidad de a 0.1 antes de achicar', () => {
    const f = fake(200); // 0.7 → 140 KB; 0.6 → 120 KB
    const u = fitToBudget(f.encodeAt, 0.7, 125 * 1024);
    expect(f.tried).toEqual([
      [0.7, 1],
      [0.6, 1],
    ]);
    expect(dataUrlBytes(u)).toBeLessThanOrEqual(125 * 1024);
  });

  it('si la calidad mínima no alcanza, achica ×0.8', () => {
    const f = fake(400); // a 0.45 sigue en 180 KB → escala
    const u = fitToBudget(f.encodeAt, 0.7, 120 * 1024);
    expect(f.tried.some(([, s]) => s < 1)).toBe(true);
    expect(Math.min(...f.tried.map(([q]) => q))).toBeGreaterThanOrEqual(0.45);
    expect(dataUrlBytes(u)).toBeLessThanOrEqual(120 * 1024);
  });

  it('si nada entra, devuelve la más chica probada', () => {
    const f = fake(100000);
    const u = fitToBudget(f.encodeAt, 0.7, 1024);
    const sizes = f.tried.map(([q, s]) => dataUrlBytes(f.encodeAt(q, s)));
    expect(dataUrlBytes(u)).toBe(Math.min(...sizes));
  });
});
