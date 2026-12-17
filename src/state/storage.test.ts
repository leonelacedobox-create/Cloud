import { describe, expect, it } from 'vitest';
import { STORAGE_PREFIX } from '@/config/app';
import { LOCAL_BUDGET_BYTES } from '@/core/storage/budget';
import { storageUsage } from './storage';

const fake = (entries: Record<string, string>) => {
  const keys = Object.keys(entries);
  return { length: keys.length, key: (i: number) => keys[i] ?? null, getItem: (k: string) => entries[k] ?? null };
};

describe('uso de almacenamiento', () => {
  it('cuenta sólo las claves de la app, en bytes UTF-16, de mayor a menor', () => {
    const u = storageUsage(fake({ [`${STORAGE_PREFIX}runs`]: 'x'.repeat(1000), [`${STORAGE_PREFIX}weights`]: 'y'.repeat(10), otra: 'z'.repeat(5000) }));
    expect(u.parts.map((p) => p.name)).toEqual(['runs', 'weights']);
    expect(u.parts[0]!.bytes).toBe((`${STORAGE_PREFIX}runs`.length + 1000) * 2);
    expect(u.total).toBe(u.parts[0]!.bytes + u.parts[1]!.bytes);
    expect(u.level).toBe('ok');
  });
  it('nivel según el presupuesto; sin localStorage, vacío', () => {
    expect(storageUsage(fake({ [`${STORAGE_PREFIX}runs`]: 'x'.repeat(Math.ceil((LOCAL_BUDGET_BYTES * 0.9) / 2)) })).level).toBe('full');
    expect(storageUsage(fake({ [`${STORAGE_PREFIX}runs`]: 'x'.repeat(Math.ceil((LOCAL_BUDGET_BYTES * 0.7) / 2)) })).level).toBe('warn');
    expect(storageUsage(null)).toEqual({ total: 0, level: 'ok', parts: [] });
  });
});
