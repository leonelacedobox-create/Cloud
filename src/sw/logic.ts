/** Lógica pura del service worker (testeable en node). Sin imports: se empaqueta aparte. */

export type Route = 'shell' | 'asset' | 'tile' | 'pass';

export interface Req {
  url: string;
  method: string;
  mode: string;
}

/** Teselas del mapa oscuro (CARTO). */
export const TILE_HOST = /(^|\.)basemaps\.cartocdn\.com$/;

export const SHELL_PREFIX = 'dos-shell-';
export const TILE_CACHE = 'dos-tiles-v1';
/** ~15 KB por tesela → ~18 MB como máximo. */
export const MAX_TILES = 1200;
/** Recortar cada N teselas nuevas (no en cada una). */
export const TRIM_EVERY = 25;

export const shellCacheName = (version: string): string => SHELL_PREFIX + version;

/** Cachés de versiones anteriores del shell a borrar al activar. */
export const staleCaches = (names: readonly string[], version: string): string[] =>
  names.filter((n) => n.startsWith(SHELL_PREFIX) && n !== shellCacheName(version));

/** Cuántas entradas sobran (FIFO: las más viejas primero). */
export const overflow = (count: number, max = MAX_TILES): number => Math.max(0, count - max);

/**
 * Estrategia por pedido:
 * - shell: navegación dentro del scope → index.html cacheado (abre sin red).
 * - asset: archivos propios del build → caché primero.
 * - tile:  teselas → caché primero, se guardan al bajar.
 * - pass:  todo lo demás va directo a la red.
 */
export function routeFor(req: Req, scope: string, precache: ReadonlySet<string>): Route {
  if (req.method !== 'GET') return 'pass';
  let u: URL;
  try {
    u = new URL(req.url);
  } catch {
    return 'pass';
  }
  if (u.protocol !== 'https:' && u.protocol !== 'http:') return 'pass';
  if (TILE_HOST.test(u.hostname)) return 'tile';
  const s = new URL(scope);
  if (u.origin !== s.origin || !u.pathname.startsWith(s.pathname)) return 'pass';
  if (req.mode === 'navigate') return 'shell';
  const clean = u.origin + u.pathname;
  if (precache.has(clean) || u.pathname.startsWith(s.pathname + 'assets/')) return 'asset';
  return 'pass';
}

/** Lista de precache relativa → URLs absolutas dentro del scope. */
export const resolvePrecache = (files: readonly string[], scope: string): string[] => files.map((f) => new URL(f, scope).href);
