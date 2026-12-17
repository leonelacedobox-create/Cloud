import { describe, expect, it } from 'vitest';
import { falseDrop, falseDropText } from './falseDrop';

describe('falseDrop', () => {
  it('bajada normal no salta', () => {
    expect(falseDrop([{ date: '2026-12-15', kg: 90 }, { date: '2026-12-17', kg: 89.5 }])).toBeNull();
  });
  it('−1,4 kg en 48 h salta y separa grasa de agua', () => {
    const f = falseDrop([{ date: '2026-12-15', kg: 90 }, { date: '2026-12-16', kg: 89.6 }, { date: '2026-12-17', kg: 88.6 }]);
    expect(f).toMatchObject({ from: '2026-12-15', days: 2, dropKg: 1.4 });
    expect(f!.fatKg).toBeCloseTo(0.3, 1);
    expect(f!.waterKg).toBeCloseTo(1.1, 1);
    expect(falseDropText(f!).body).toMatch(/^−1,4 kg en 48 h/);
  });
  it('más de 2 días no cuenta', () => {
    expect(falseDrop([{ date: '2026-12-14', kg: 92 }, { date: '2026-12-17', kg: 89 }])).toBeNull();
  });
  it('umbral relativo: 1 % del peso si es mayor a 1 kg', () => {
    expect(falseDrop([{ date: '2026-12-16', kg: 150 }, { date: '2026-12-17', kg: 148.9 }])).toBeNull();
    expect(falseDrop([{ date: '2026-12-16', kg: 150 }, { date: '2026-12-17', kg: 148.5 }])).not.toBeNull();
  });
  it('mismo día no cuenta', () => {
    expect(falseDrop([{ date: '2026-12-17', kg: 95 }, { date: '2026-12-17', kg: 90 }])).toBeNull();
  });
});
