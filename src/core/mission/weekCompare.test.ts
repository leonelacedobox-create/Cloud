import { describe, expect, it } from 'vitest';
import { weekCompare, weekVerdict } from './weekCompare';

// 2026-12-17 es jueves: semana actual 14→17, anterior 7→13
const T = '2026-12-17';

describe('weekCompare', () => {
  it('sin pesajes en una semana no hay veredicto', () => {
    const r = weekCompare([{ date: '2026-12-15', kg: 90 }], T);
    expect(r.current).toMatchObject({ avg: 90, n: 1 });
    expect(r.previous.avg).toBeNull();
    expect(r.verdict).toBeNull();
  });
  it('promedios por semana calendario', () => {
    const r = weekCompare(
      [
        { date: '2026-12-06', kg: 99 }, // fuera (semana anterior a la pasada)
        { date: '2026-12-08', kg: 91 },
        { date: '2026-12-12', kg: 90.6 },
        { date: '2026-12-14', kg: 90.2 },
        { date: '2026-12-16', kg: 89.8 },
      ],
      T,
    );
    expect(r.previous).toMatchObject({ from: '2026-12-07', to: '2026-12-13', avg: 90.8, n: 2 });
    expect(r.current).toMatchObject({ from: '2026-12-14', to: T, avg: 90, n: 2 });
    expect(r.delta).toBe(-0.8);
    expect(r.verdict).toBe('advance');
  });
  it('umbrales', () => {
    expect(weekVerdict(-0.2)).toBe('advance');
    expect(weekVerdict(-0.19)).toBe('stalled');
    expect(weekVerdict(0.1)).toBe('stalled');
    expect(weekVerdict(0.2)).toBe('regress');
  });
});
