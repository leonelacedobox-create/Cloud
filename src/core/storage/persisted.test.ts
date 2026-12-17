import { describe, expect, it, vi } from 'vitest';
import { memoryStorage } from '@/test/memoryStorage';
import { createPersistedStore } from './persisted';

const num = (d: unknown) => (typeof d === 'number' ? d : null);

describe('createPersistedStore', () => {
  it('guarda, carga y resetea', () => {
    const storage = memoryStorage();
    const a = createPersistedStore({ key: 't:a', version: 1, initial: 0, parse: num, storage });
    a.set(5);
    expect(JSON.parse(storage.data['t:a']!)).toEqual({ v: 1, data: 5 });
    const b = createPersistedStore({ key: 't:a', version: 1, initial: 0, parse: num, storage });
    expect(b.get()).toBe(5);
    b.reset();
    expect(b.get()).toBe(0);
    expect(storage.data['t:a']).toBeUndefined();
  });

  it('acepta updater y notifica a suscriptores', () => {
    const s = createPersistedStore({ key: 't:b', version: 1, initial: 1, parse: num, storage: memoryStorage() });
    const fn = vi.fn();
    s.subscribe(fn);
    s.set((p) => p + 1);
    expect(s.get()).toBe(2);
    expect(fn).toHaveBeenCalledTimes(1);
    s.set(2); // mismo valor: no notifica
    expect(fn).toHaveBeenCalledTimes(1);
  });

  it('migra desde versiones anteriores y descarta datos inválidos o futuros', () => {
    const storage = memoryStorage({
      old: JSON.stringify({ v: 1, data: { kg: 90 } }),
      bad: '{roto',
      future: JSON.stringify({ v: 9, data: 1 }),
    });
    const migrated = createPersistedStore({
      key: 'old',
      version: 2,
      initial: 0,
      storage,
      parse: (d, from) => (from === 1 ? (d as { kg: number }).kg : num(d)),
    });
    expect(migrated.get()).toBe(90);
    expect(createPersistedStore({ key: 'bad', version: 1, initial: 7, parse: num, storage }).get()).toBe(7);
    expect(createPersistedStore({ key: 'future', version: 1, initial: 7, parse: num, storage }).get()).toBe(7);
  });

  it('registra el error si escribir falla, sin perder el estado en memoria', () => {
    const storage = memoryStorage();
    storage.setItem = () => {
      throw new Error('QuotaExceededError');
    };
    const s = createPersistedStore({ key: 't:c', version: 1, initial: 0, parse: num, storage });
    s.set(3);
    expect(s.get()).toBe(3);
    expect(s.lastError()?.message).toBe('QuotaExceededError');
  });
});
