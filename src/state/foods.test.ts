import { describe, expect, it } from 'vitest';
import { parseShortcuts, recentFoods } from './foods';

describe('foods', () => {
  it('parse descarta basura', () => {
    expect(parseShortcuts('x')).toBeNull();
    expect(parseShortcuts([{ id: 'a', label: 'X', kcal: 1, p: 0, c: 0, f: 0 }, { id: 'b' }])).toHaveLength(1);
  });
  it('recientes: distintos por nombre, más nuevo primero, excluye atajos', () => {
    const days = {
      '2026-12-01': { food: [{ id: '1', ts: 1, kcal: 300, label: 'Milanesa' }, { id: '2', ts: 2, kcal: 100 }], waterMl: 0, sleepH: null, checks: {} },
      '2026-12-02': {
        food: [
          { id: '3', ts: 3, kcal: 320, label: 'milanesa', p: 30 },
          { id: '4', ts: 4, kcal: 78, label: 'Huevo' },
          { id: '5', ts: 5, kcal: 500, label: 'Pizza' },
        ],
        waterMl: 0,
        sleepH: null,
        checks: {},
      },
    };
    const r = recentFoods(days, 4, ['Huevo']);
    expect(r.map((x) => x.label)).toEqual(['Pizza', 'milanesa']);
    expect(r[1]).toMatchObject({ kcal: 320, p: 30, c: 0, f: 0 });
  });
});
