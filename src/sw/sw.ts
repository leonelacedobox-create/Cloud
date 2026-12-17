/// <reference lib="webworker" />
import { overflow, resolvePrecache, routeFor, shellCacheName, staleCaches, TILE_CACHE, TRIM_EVERY } from './logic';

declare const __SW_PRECACHE__: string[];
declare const __SW_VERSION__: string;

const sw = self as unknown as ServiceWorkerGlobalScope;
const VERSION = __SW_VERSION__;
const SHELL = shellCacheName(VERSION);
const scope = sw.registration.scope;
const PRECACHE = resolvePrecache(__SW_PRECACHE__, scope);
const PRECACHE_SET = new Set(PRECACHE);
const INDEX = new URL('index.html', scope).href;

sw.addEventListener('install', (e) => {
  e.waitUntil(
    caches.open(SHELL).then((c) => c.addAll(PRECACHE.map((u) => new Request(u, { cache: 'reload' })))),
  );
});

sw.addEventListener('activate', (e) => {
  e.waitUntil(
    (async () => {
      const names = await caches.keys();
      await Promise.all(staleCaches(names, VERSION).map((n) => caches.delete(n)));
      await sw.clients.claim();
    })(),
  );
});

sw.addEventListener('message', (e) => {
  const d = e.data as { type?: string } | null;
  if (d?.type === 'SKIP_WAITING') void sw.skipWaiting();
  if (d?.type === 'VERSION') e.ports[0]?.postMessage({ version: VERSION });
});

async function fromShell(req: Request): Promise<Response> {
  const c = await caches.open(SHELL);
  const hit = (await c.match(INDEX, { ignoreVary: true })) ?? (await c.match(scope, { ignoreVary: true }));
  if (hit) return hit;
  return fetch(req);
}

async function cacheFirst(req: Request): Promise<Response> {
  const c = await caches.open(SHELL);
  // ignoreVary: los servidores mandan «Vary: Origin» y los módulos ES piden con Origin
  const hit = await c.match(req, { ignoreSearch: true, ignoreVary: true });
  if (hit) return hit;
  const res = await fetch(req);
  if (res.ok && res.type === 'basic') void c.put(req, res.clone());
  return res;
}

let tilePuts = 0;
async function trimTiles(c: Cache) {
  const keys = await c.keys();
  const n = overflow(keys.length);
  await Promise.all(keys.slice(0, n).map((k) => c.delete(k)));
}

async function tile(req: Request): Promise<Response> {
  const c = await caches.open(TILE_CACHE);
  const hit = await c.match(req, { ignoreVary: true });
  if (hit) return hit;
  try {
    const res = await fetch(req);
    // sólo respuestas CORS legibles: las opacas pesan ~7 MB c/u en la cuota de Chrome
    if (res.ok && res.type === 'cors') {
      await c.put(req, res.clone());
      if (++tilePuts % TRIM_EVERY === 0) void trimTiles(c);
    }
    return res;
  } catch {
    return new Response(null, { status: 504, statusText: 'offline' });
  }
}

sw.addEventListener('fetch', (e) => {
  const r = e.request;
  const route = routeFor({ url: r.url, method: r.method, mode: r.mode }, scope, PRECACHE_SET);
  if (route === 'shell') e.respondWith(fromShell(r));
  else if (route === 'asset') e.respondWith(cacheFirst(r));
  else if (route === 'tile') e.respondWith(tile(r));
});
