import { afterAll, describe, expect, it, vi } from 'vitest';

/** Permiso de ubicación: se lee sin diálogo, y habilitarlo en los ajustes rearma el GPS solo. */
describe('permiso de ubicación', () => {
  const g = globalThis as Record<string, unknown>;
  const saved = { navigator: g.navigator, window: g.window, document: g.document };
  let watches = 0;
  let fail: ((e: unknown) => void) | null = null;
  let deliver: ((p: unknown) => void) | null = null;
  const perm = { state: 'prompt' as PermissionState, fn: null as null | (() => void), addEventListener: (_: string, f: () => void) => void (perm.fn = f), removeEventListener: () => void (perm.fn = null) };
  const listeners: Record<string, () => void> = {};
  const doc = { visibilityState: 'visible', addEventListener: (k: string, f: () => void) => void (listeners[k] = f), removeEventListener: () => {} };
  Object.defineProperty(globalThis, 'navigator', {
    configurable: true,
    value: {
      userAgent: 'Mozilla/5.0 (Linux; Android 14)',
      geolocation: { watchPosition: (ok: (p: unknown) => void, err: (e: unknown) => void) => ((deliver = ok), (fail = err), ++watches), clearWatch: () => {} },
      permissions: { query: async () => perm },
    },
  });
  g.window = { isSecureContext: true };
  g.document = doc;
  afterAll(() => {
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: saved.navigator });
    g.window = saved.window;
    g.document = saved.document;
  });
  const DENIED = { code: 1, PERMISSION_DENIED: 1, TIMEOUT: 3 };

  it('rechazado → bloqueado → habilitado en ajustes: se rearma sin tocar nada', async () => {
    vi.useFakeTimers();
    vi.setSystemTime(1_766_000_000_000);
    const gps = await import('./gps');
    const release = gps.acquireGps();
    await vi.advanceTimersByTimeAsync(0);
    expect(gps.gpsStore.get().perm).toBe('prompt');
    expect(gps.gpsStore.get().since).toBe(1_766_000_000_000);
    fail!(DENIED);
    expect(gps.issueOf(gps.gpsStore.get(), Date.now(), false)?.code).toBe('denied');
    // volver a la app con el permiso todavía «a preguntar»: no se insiste con el diálogo
    listeners.visibilitychange!();
    expect(watches).toBe(1);
    perm.state = 'denied';
    perm.fn!.call(perm);
    expect(gps.issueOf(gps.gpsStore.get(), Date.now(), false)?.code).toBe('blocked');
    perm.state = 'granted';
    perm.fn!.call(perm);
    expect(watches).toBe(2);
    expect(gps.gpsStore.get().status).toBe('acquiring');
    deliver!({ coords: { latitude: -34.6, longitude: -58.4, accuracy: 5, altitude: null, speed: null }, timestamp: Date.now() });
    expect(gps.gpsStore.get().status).toBe('locked');
    expect(gps.issueOf(gps.gpsStore.get(), Date.now(), false)).toBeNull();
    // ubicación del teléfono apagada: al volver de los ajustes, reintenta solo
    fail!({ code: 2, PERMISSION_DENIED: 1, TIMEOUT: 3 });
    expect(gps.gpsStore.get().status).toBe('unavailable');
    listeners.visibilitychange!();
    expect(watches).toBe(3);
    // sin satélites: tras 45 s buscando sin una sola lectura
    release();
    expect(gps.gpsStore.get().since).toBeNull();
    vi.useRealTimers();
  });
});
