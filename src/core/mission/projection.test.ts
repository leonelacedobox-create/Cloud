import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { projection } from './projection';

const T = '2026-12-17';
const line = (start: number, perDay: number, n = 15) => Array.from({ length: n }, (_, i) => ({ date: addDays(T, i - (n - 1)), kg: start + perDay * i }));

describe('projection', () => {
  it('pocos pesajes: sin proyección', () => {
    expect(projection([{ date: T, kg: 90 }], 80, '2027-06-01', T).kind).toBe('insufficient');
  });
  it('ritmo exacto: 30/60/90 sobre la recta', () => {
    const p = projection(line(100, -0.1), 80, addDays(T, 200), T);
    if (p.kind !== 'ok') throw new Error();
    expect(p.smoothKg).toBeCloseTo(98.6, 1);
    expect(p.rateKgWeek).toBeCloseTo(-0.7, 2);
    expect(p.rows.map((r) => r.actualKg)).toEqual([95.6, 92.6, 89.6]);
    // exigido: 18,6 kg en 200 días = 0,093/día
    expect(p.rows[0]!.requiredKg).toBeCloseTo(95.81, 1);
    expect(p.rows[0]!.gapKg).toBeLessThan(0);
  });
  it('estancado: queda atrasado contra el exigido', () => {
    const p = projection(line(90, 0), 80, addDays(T, 100), T);
    if (p.kind !== 'ok') throw new Error();
    expect(p.rows[2]!.actualKg).toBe(90);
    expect(p.rows[2]!.requiredKg).toBe(81);
    expect(p.rows[2]!.gapKg).toBe(9);
  });
  it('límite vencido o cercano: el exigido no baja de la meta', () => {
    const p = projection(line(90, -0.05), 85, addDays(T, 10), T);
    if (p.kind !== 'ok') throw new Error();
    expect(p.rows.every((r) => r.requiredKg === 85)).toBe(true);
  });
  it('marca cuándo llega a la meta', () => {
    const p = projection(line(82, -0.1), 80, addDays(T, 300), T);
    if (p.kind !== 'ok') throw new Error();
    expect(p.rows.map((r) => r.reached)).toEqual([true, true, true]);
  });
});
