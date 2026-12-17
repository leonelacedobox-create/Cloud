import { describe, expect, it, vi } from 'vitest';
import { memoryStorage } from '@/test/memoryStorage';
import { createPersistedStore, flushAllStores, setWriteErrorHandler, setWriteRecoveredHandler } from './persisted';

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
    s.reset(); // los pendientes son globales: que no queden para los tests de abajo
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

/** localStorage en memoria con cupo de caracteres (clave + valor), como el del navegador. */
function quotaStorage(cap: number) {
  const s = memoryStorage();
  const used = (skip: string) => Object.entries(s.data).reduce((t, [k, v]) => (k === skip ? t : t + k.length + v.length), 0);
  s.setItem = (k, v) => {
    if (used(k) + k.length + v.length > cap) throw new Error('QuotaExceededError');
    s.data[k] = v;
  };
  return s;
}

describe('almacenamiento lleno', () => {
  const list = (d: unknown) => (Array.isArray(d) ? (d as string[]) : null);
  const make = (key: string, storage: ReturnType<typeof quotaStorage>) => createPersistedStore<string[]>({ key, version: 1, initial: [], parse: list, storage });

  it('avisa una vez por store, aunque siga fallando (sin bucle de avisos)', () => {
    const storage = quotaStorage(60);
    const calls: [string, boolean][] = [];
    setWriteErrorHandler((k, _e, fresh) => calls.push([k, fresh]));
    const a = make('f:a', storage);
    a.set(['x'.repeat(80)]);
    a.set(['y'.repeat(80)]);
    expect(calls).toEqual([
      ['f:a', true],
      ['f:a', false],
    ]);
    // un reintento sin cambios nuevos que vuelve a fallar no avisa (la copia de emergencia reintenta: sería un bucle)
    flushAllStores();
    expect(calls).toHaveLength(2);
    expect(a.lastError()).not.toBeNull();
    a.reset();
    setWriteErrorHandler(null);
  });

  it('lo que falló se reintenta al liberar lugar otro store, sin esperar un cambio propio', () => {
    const storage = quotaStorage(120);
    let recovered = 0;
    setWriteRecoveredHandler(() => recovered++);
    const big = make('f:big', storage);
    const weights = make('f:w', storage);
    big.set(['b'.repeat(70)]);
    weights.set(['77,7']);
    weights.set(['77,7', 'x'.repeat(30)]); // no entra
    expect(weights.lastError()).not.toBeNull();
    expect(storage.getItem('f:w')).toBe(JSON.stringify({ v: 1, data: ['77,7'] }));
    return Promise.resolve()
      .then(() => big.set(['b'.repeat(10)])) // compactar: ocupa menos
      .then(() => new Promise((r) => setTimeout(r, 0)))
      .then(() => {
        expect(weights.lastError()).toBeNull();
        expect(JSON.parse(storage.getItem('f:w')!).data).toEqual(['77,7', 'x'.repeat(30)]);
        expect(recovered).toBe(1);
        big.reset();
        weights.reset();
        setWriteRecoveredHandler(null);
      });
  });

  it('flush (al ocultar o cerrar) reintenta lo que falló aunque no haya cambios nuevos', () => {
    const storage = quotaStorage(80);
    const s = make('f:s', storage);
    storage.setItem('ajeno', 'z'.repeat(60));
    s.set(['dato']);
    expect(s.lastError()).not.toBeNull();
    storage.removeItem('ajeno'); // se liberó lugar por fuera
    flushAllStores();
    expect(s.lastError()).toBeNull();
    expect(JSON.parse(storage.getItem('f:s')!).data).toEqual(['dato']);
    s.reset();
  });

  it('releer de disco descarta lo pendiente: no se reintenta ni se anuncia como guardado', () => {
    const storage = quotaStorage(80);
    let recovered = 0;
    setWriteRecoveredHandler(() => recovered++);
    const s = make('f:r', storage);
    storage.setItem('ajeno', 'z'.repeat(60));
    s.set(['pendiente']);
    expect(s.lastError()).not.toBeNull();
    storage.removeItem('ajeno');
    storage.setItem('f:r', JSON.stringify({ v: 1, data: ['importado'] }));
    s.reload();
    expect(s.lastError()).toBeNull();
    flushAllStores();
    expect(JSON.parse(storage.getItem('f:r')!).data).toEqual(['importado']);
    expect(recovered).toBe(0);
    s.reset();
    setWriteRecoveredHandler(null);
  });
});
