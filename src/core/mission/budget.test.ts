import { describe, expect, it } from 'vitest';
import { dayBudget } from './budget';

describe('dayBudget', () => {
  it('correr amplía, comer descuenta', () => {
    const b = dayBudget(1800, 1200, 400);
    expect(b.available).toBe(2200);
    expect(b.remaining).toBe(1000);
    expect(b.over).toBe(false);
  });
  it('excedido', () => {
    const b = dayBudget(1800, 2100, 0);
    expect(b.remaining).toBe(-300);
    expect(b.over).toBe(true);
  });
});
