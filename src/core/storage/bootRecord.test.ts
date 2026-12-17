import { describe, expect, it } from 'vitest';
import { STORAGE_KEYS } from '@/config/app';
import { registerBoot } from './bootRecord';
import type { StorageLike } from './localStore';

function memoryStorageLegacy(seed: Record<string, string> = {}): StorageLike & { data: Record<string, string> } {
  const data = { ...seed };
  return {
    data,
    getItem: (k) => (k in data ? data[k]! : null),
    setItem: (k, v) => {
      data[k] = v;
    },
    removeItem: (k) => {
      delete data[k];
    },
  };
}

describe('registerBoot', () => {
  it('crea el registro en el primer arranque', () => {
    const s = memoryStorageLegacy();
    const now = new Date('2026-12-17T10:00:00Z');
    const r = registerBoot(s, '0.0.1', now);
    expect(r).toEqual({
      firstBoot: now.toISOString(),
      lastBoot: now.toISOString(),
      bootCount: 1,
      version: '0.0.1',
    });
    expect(JSON.parse(s.data[STORAGE_KEYS.boot]!)).toEqual(r);
  });

  it('incrementa el contador y conserva el primer arranque', () => {
    const s = memoryStorageLegacy();
    registerBoot(s, '0.0.1', new Date('2026-12-17T10:00:00Z'));
    const r = registerBoot(s, '0.0.2', new Date('2026-12-18T10:00:00Z'));
    expect(r?.bootCount).toBe(2);
    expect(r?.firstBoot).toBe('2026-12-17T10:00:00.000Z');
    expect(r?.lastBoot).toBe('2026-12-18T10:00:00.000Z');
    expect(r?.version).toBe('0.0.2');
  });

  it('se recupera de datos corruptos', () => {
    const s = memoryStorageLegacy({ [STORAGE_KEYS.boot]: '{basura' });
    expect(registerBoot(s, '0.0.1')?.bootCount).toBe(1);
    const s2 = memoryStorageLegacy({ [STORAGE_KEYS.boot]: '{"bootCount":"x"}' });
    expect(registerBoot(s2, '0.0.1')?.bootCount).toBe(1);
  });

  it('devuelve null sin almacenamiento o si escribir falla', () => {
    expect(registerBoot(null, '0.0.1')).toBeNull();
    const broken: StorageLike = {
      getItem: () => null,
      setItem: () => {
        throw new Error('QuotaExceededError');
      },
      removeItem: () => {},
    };
    expect(registerBoot(broken, '0.0.1')).toBeNull();
  });
});
