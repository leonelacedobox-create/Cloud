import { describe, expect, it } from 'vitest';
import { trend } from './trend';

describe('trend', () => {
  it('sin datos suficientes', () => {
    expect(trend([{ date: '2026-12-01', kg: 90 }]).direction).toBeNull();
  });
  it('bajada, subida y estable', () => {
    expect(trend([{ date: '2026-12-01', kg: 90 }, { date: '2026-12-02', kg: 89.6 }]).direction).toBe('down');
    expect(trend([{ date: '2026-12-01', kg: 90 }, { date: '2026-12-02', kg: 90.3 }]).direction).toBe('up');
    expect(trend([{ date: '2026-12-01', kg: 90 }, { date: '2026-12-02', kg: 90.02 }]).direction).toBe('flat');
  });
  it('delta semanal contra el pesaje de hace 7 días o antes', () => {
    const t = trend([
      { date: '2026-12-01', kg: 92 },
      { date: '2026-12-05', kg: 91 },
      { date: '2026-12-10', kg: 90.5 },
      { date: '2026-12-12', kg: 90 },
    ]);
    expect(t.weekDelta).toBeCloseTo(-1); // vs 12-05
    expect(t.lastDelta).toBeCloseTo(-0.5);
  });
});
