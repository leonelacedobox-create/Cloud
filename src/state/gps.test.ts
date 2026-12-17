import { describe, expect, it } from 'vitest';
import { statusFor } from './gps';

describe('statusFor', () => {
  it('fijada con buena precisión, débil si no', () => {
    const f = { lat: 0, lon: 0, t: 0, alt: null, speed: null };
    expect(statusFor({ ...f, acc: 8 })).toBe('locked');
    expect(statusFor({ ...f, acc: 60 })).toBe('weak');
  });
});

describe('perro guardián del GPS', async () => {
  const { vi, afterAll } = await import('vitest');
  const g = globalThis as Record<string, unknown>;
  const saved = { navigator: g.navigator, window: g.window, document: g.document };
  let watches = 0;
  let cleared = 0;
  let deliver: ((p: unknown) => void) | null = null;
  let fail: ((e: unknown) => void) | null = null;
  const doc = { visibilityState: 'visible', addEventListener: () => {}, removeEventListener: () => {} };
  Object.defineProperty(globalThis, 'navigator', {
    configurable: true,
    value: {
      geolocation: {
        watchPosition: (ok: (p: unknown) => void, err: (e: unknown) => void) => ((deliver = ok), (fail = err), ++watches),
        clearWatch: () => void cleared++,
      },
    },
  });
  g.window = { isSecureContext: true };
  g.document = doc;
  afterAll(() => {
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: saved.navigator });
    g.window = saved.window;
    g.document = saved.document;
  });
  const pos = (t: number) => ({ coords: { latitude: -34.6, longitude: -58.4, accuracy: 6, altitude: null, speed: null }, timestamp: t });

  it('rearma watchPosition tras 25 s sin lecturas con la app visible; no antes de la primera, con la app oculta ni con permiso denegado', async () => {
    vi.useFakeTimers();
    vi.setSystemTime(1_766_000_000_000);
    const gps = await import('./gps');
    const release = gps.acquireGps();
    expect(watches).toBe(1);
    vi.advanceTimersByTime(90_000); // sin primera lectura (arranque en frío, diálogo de permiso abierto): no se toca
    expect(watches).toBe(1);
    deliver!(pos(Date.now()));
    vi.advanceTimersByTime(20_000);
    deliver!(pos(Date.now()));
    vi.advanceTimersByTime(20_000); // 20 s desde la última: todavía no
    expect(watches).toBe(1);
    vi.advanceTimersByTime(10_000); // 30 s sin nada: rearma
    expect(watches).toBe(2);
    expect(cleared).toBe(1);
    expect(gps.gpsRestarts).toBe(1);
    doc.visibilityState = 'hidden';
    vi.advanceTimersByTime(120_000);
    expect(watches).toBe(2); // oculta: no se toca
    doc.visibilityState = 'visible';
    fail!({ code: 1, PERMISSION_DENIED: 1, TIMEOUT: 3 });
    expect(gps.gpsStore.get().status).toBe('denied');
    vi.advanceTimersByTime(120_000);
    expect(watches).toBe(2); // denegado: no se insiste
    expect(gps.gpsBlocked('denied') && gps.gpsBlocked('insecure') && gps.gpsBlocked('unsupported')).toBe(true);
    expect(gps.gpsBlocked('unavailable') || gps.gpsBlocked('weak')).toBe(false);
    gps.retryGps(); // habilitó la ubicación en los ajustes y tocó Reintentar
    expect(watches).toBe(3);
    expect(gps.gpsStore.get().status).not.toBe('denied');
    deliver!(pos(Date.now()));
    expect(gps.gpsStore.get().status).toBe('locked');
    release();
    expect(cleared).toBe(3);
    vi.advanceTimersByTime(60_000);
    expect(watches).toBe(3); // apagado: el guardián también
    vi.useRealTimers();
  });
});
