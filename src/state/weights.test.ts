import { describe, expect, it } from 'vitest';
import { latestEntry, upsertEntry } from './weights';

describe('upsertEntry', () => {
  it('ordena por fecha y reemplaza el mismo día', () => {
    let l = upsertEntry([], 90, '2026-12-18', 2);
    l = upsertEntry(l, 91, '2026-12-17', 1);
    l = upsertEntry(l, 89.6, '2026-12-18', 3);
    expect(l.map((e) => [e.date, e.kg])).toEqual([
      ['2026-12-17', 91],
      ['2026-12-18', 89.6],
    ]);
    expect(latestEntry(l)?.kg).toBe(89.6);
    expect(latestEntry([])).toBeNull();
  });
});
