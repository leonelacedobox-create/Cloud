import { describe, expect, it } from 'vitest';
import { weightAt } from './ControlPhotos';

describe('weightAt', () => {
  const e = [
    { date: '2026-12-01', kg: 92, ts: 0 },
    { date: '2026-12-08', kg: 90, ts: 0 },
  ];
  it('toma el último pesaje en o antes de la fecha', () => {
    expect(weightAt(e, '2026-12-05', 95)).toBe(92);
    expect(weightAt(e, '2026-12-08', 95)).toBe(90);
    expect(weightAt(e, '2026-11-01', 95)).toBe(95);
  });
});
