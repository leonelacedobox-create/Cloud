import { afterEach, describe, expect, it, vi } from 'vitest';
import { quotaUse, requestPersist, storageHealth } from './persist';

describe('persistencia', () => {
  afterEach(() => vi.unstubAllGlobals());
  it('sin API → nulls', async () => {
    vi.stubGlobal('navigator', {});
    expect(await storageHealth()).toEqual({ persisted: null, usage: null, quota: null });
    expect(await requestPersist()).toBeNull();
  });
  it('lee estado y estimación', async () => {
    vi.stubGlobal('navigator', { storage: { persisted: async () => true, estimate: async () => ({ usage: 500, quota: 1000 }), persist: async () => true } });
    const h = await storageHealth();
    expect(h).toEqual({ persisted: true, usage: 500, quota: 1000 });
    expect(quotaUse(h)).toBe(0.5);
    expect(await requestPersist()).toBe(true);
  });
  it('errores de la API no rompen', async () => {
    vi.stubGlobal('navigator', { storage: { persisted: async () => Promise.reject(new Error('x')), persist: async () => Promise.reject(new Error('x')) } });
    expect((await storageHealth()).persisted).toBeNull();
    expect(await requestPersist()).toBeNull();
  });
});

describe('fmtBytes', async () => {
  const { fmtBytes } = await import('./usage');
  it('escala B → KB → MB → GB', () => {
    expect(fmtBytes(512)).toBe('512 B');
    expect(fmtBytes(1536)).toBe('1,5 KB');
    expect(fmtBytes(5 * 1024 * 1024)).toBe('5,00 MB');
    expect(fmtBytes(10 * 1024 ** 3)).toBe('10,0 GB');
  });
});
