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

  it('valida sobres ajenos con el mismo parse/migración, sin escribir', () => {
    const storage = memoryStorage({ x: JSON.stringify({ v: 2, data: 5 }) });
    const s = createPersistedStore({ key: 'x', version: 2, initial: 0, storage, parse: (d, from) => (from === 1 ? (d as { kg: number }).kg : num(d)) });
    expect(s.validate({ v: 1, data: { kg: 88 } })).toEqual({ status: 'ok', value: 88 });
    expect(s.validate({ v: 2, data: 3 })).toEqual({ status: 'ok', value: 3 });
    expect(s.validate({ v: 3, data: 3 })).toEqual({ status: 'future' });
    expect(s.validate({ v: 2, data: 'x' })).toEqual({ status: 'invalid' });
    expect(s.validate({ data: 3 })).toEqual({ status: 'invalid' });
    expect(s.validate([1])).toEqual({ status: 'invalid' });
    expect(s.validate(null)).toEqual({ status: 'invalid' });
    expect(s.get()).toBe(5);
    expect(storage.getItem('x')).toBe(JSON.stringify({ v: 2, data: 5 }));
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

describe('escritura diferida', () => {
  it('agrupa escrituras y flush las fuerza', async () => {
    const storage = memoryStorage();
    let writes = 0;
    const orig = storage.setItem;
    storage.setItem = (k, v) => {
      writes++;
      orig(k, v);
    };
    const s = createPersistedStore({ key: 'dos:defer', version: 1, initial: 0, parse: (d) => (typeof d === 'number' ? d : null), storage, defer: true });
    s.set(1);
    s.set(2);
    s.set(3);
    expect(s.get()).toBe(3);
    expect(writes).toBe(0);
    s.flush();
    expect(writes).toBe(1);
    expect(JSON.parse(storage.getItem('dos:defer')!)).toEqual({ v: 1, data: 3 });
    s.set(4);
    await new Promise((r) => setTimeout(r, 100));
    expect(writes).toBe(2);
    s.flush(); // nada pendiente
    expect(writes).toBe(2);
  });
});
