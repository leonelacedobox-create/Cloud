import { describe, expect, it } from 'vitest';
import { overflow, resolvePrecache, routeFor, shellCacheName, staleCaches } from './logic';

const SCOPE = 'https://user.github.io/Cloud/';
const PRE = new Set(resolvePrecache(['index.html', 'manifest.webmanifest', 'icons/icon-192.png', 'assets/index-abc.js'], SCOPE));
const r = (url: string, mode = 'no-cors', method = 'GET') => routeFor({ url, method, mode }, SCOPE, PRE);

describe('service worker: rutas', () => {
  it('navegación dentro del scope → shell (abre sin red)', () => {
    expect(r(SCOPE, 'navigate')).toBe('shell');
    expect(r(SCOPE + '?go=run', 'navigate')).toBe('shell');
  });
  it('archivos del build → caché primero (ignora query)', () => {
    expect(r(SCOPE + 'assets/index-abc.js')).toBe('asset');
    expect(r(SCOPE + 'assets/RunMap-zzz.js')).toBe('asset');
    expect(r(SCOPE + 'icons/icon-192.png?v=1')).toBe('asset');
    expect(r(SCOPE + 'manifest.webmanifest')).toBe('asset');
  });
  it('teselas CARTO → caché de mapa', () => {
    expect(r('https://a.basemaps.cartocdn.com/dark_all/15/1/2@2x.png', 'cors')).toBe('tile');
  });
  it('fuera del scope, otros orígenes, no-GET, esquemas raros → red', () => {
    expect(r('https://user.github.io/otro/index.html', 'navigate')).toBe('pass');
    expect(r('https://example.com/x.js')).toBe('pass');
    expect(r(SCOPE + 'assets/index-abc.js', 'cors', 'POST')).toBe('pass');
    expect(r('chrome-extension://abc/x.js')).toBe('pass');
    expect(r('data:text/plain,hola')).toBe('pass');
    expect(r(SCOPE + 'desconocido.json')).toBe('pass');
  });
  it('limpieza de versiones viejas del shell', () => {
    expect(staleCaches(['dos-shell-1', 'dos-shell-2', 'dos-tiles-v1', 'otra'], '2')).toEqual(['dos-shell-1']);
    expect(shellCacheName('2')).toBe('dos-shell-2');
  });
  it('tope de teselas', () => {
    expect(overflow(1199, 1200)).toBe(0);
    expect(overflow(1250, 1200)).toBe(50);
  });
  it('precache relativo al scope', () => {
    expect(resolvePrecache(['index.html'], SCOPE)).toEqual(['https://user.github.io/Cloud/index.html']);
  });
});
