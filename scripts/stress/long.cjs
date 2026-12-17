// Historia larga (C2 0.0.97): siembra la salida de long.ts, agrega fotos reales al tope y mide.
// uso: npm run build && npx vite preview --port 4173, y en otra terminal:
//   node scripts/stress/long.cjs /tmp/long5.json 4 fotos   (4 = CPU 4× más lenta; «fotos» llena galería y fotos fijas)
const fs = require('fs');
const { chromium, devices } = require('playwright');
const { makePhotos } = require('./photos.cjs');
const seed = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const THR = +(process.argv[3] ?? 4);
const PHOTOS = process.argv[4] === 'fotos';
const URL = process.env.URL ?? 'http://localhost:4173/';

(async () => {
  const b = await chromium.launch();
  const ctx = await b.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1 });
  await ctx.addInitScript((s) => {
    if (!localStorage.getItem('dos:seeded')) {
      for (const [k, v] of Object.entries(s)) localStorage.setItem(k, JSON.stringify(v));
      localStorage.setItem('dos:seeded', '1');
    }
    window.__long = [];
    new PerformanceObserver((l) => l.getEntries().forEach((e) => window.__long.push(Math.round(e.duration)))).observe({ type: 'longtask', buffered: true });
  }, seed);
  const p = await ctx.newPage();
  const errs = [];
  p.on('pageerror', (e) => errs.push(e.message));
  p.on('console', (m) => m.type() === 'error' && !/tile|Failed to load resource/.test(m.text()) && errs.push(m.text()));
  const cdp = await ctx.newCDPSession(p);
  await cdp.send('Performance.enable');
  const out = { throttle: THR, photos: PHOTOS };
  // primera carga: siembra y cierre de días (sin medir)
  let t = Date.now();
  await p.goto(URL);
  await p.getByText('Estado de misión').first().waitFor({ timeout: 60000 });
  out.firstBootMs = Date.now() - t;
  await p.waitForTimeout(4000);
  if (PHOTOS) out.photoChars = await p.evaluate(makePhotos, { gallery: 20, days: Math.round((Date.now() - Date.parse(seed['dos:profile'].data.startDate)) / 864e5) });
  const lsKB = () =>
    p.evaluate(() => {
      let tot = 0;
      const per = {};
      for (let i = 0; i < localStorage.length; i++) {
        const k = localStorage.key(i);
        const n = (k.length + localStorage.getItem(k).length) * 2;
        tot += n;
        per[k] = Math.round(n / 1024);
      }
      return { total: Math.round(tot / 1024), pct: Math.round((tot / (5 * 1048576)) * 100), per };
    });
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: THR });
  t = Date.now();
  await p.reload();
  await p.getByText('Estado de misión').first().waitFor({ timeout: 60000 });
  out.bootToHudMs = Date.now() - t;
  await p.waitForTimeout(3000);
  out.longTasksBoot = await p.evaluate(() => window.__long.slice());
  const heap = async () => {
    await cdp.send('HeapProfiler.collectGarbage');
    const m = (await cdp.send('Performance.getMetrics')).metrics;
    const g = (n) => m.find((x) => x.name === n)?.value;
    return { heapMB: +(g('JSHeapUsedSize') / 1048576).toFixed(1), nodes: g('Nodes') };
  };
  out.hud = await heap();
  out.ls = await lsKB();
  const nav = p.getByRole('navigation').last();
  const settle = () => p.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
  const sw = async (name, sel) => {
    await p.evaluate(() => (window.__long = []));
    const t0 = Date.now();
    await nav.getByRole('button', { name }).click();
    await p.locator(sel).first().waitFor();
    await settle();
    return { ms: Date.now() - t0, maxLong: Math.max(0, ...(await p.evaluate(() => window.__long))) };
  };
  out.tabs = {};
  out.tabs.peso = await sw(/peso/i, 'main h1:has-text("Peso")');
  out.tabs.historial = await sw(/historial/i, 'main h1:has-text("Historial")');
  await p.evaluate(() => (window.__long = []));
  t = Date.now();
  await p.getByRole('radio', { name: /Análisis/i }).click();
  await p.getByText('Evolución de ritmo').first().waitFor();
  await settle();
  out.analysis = { ms: Date.now() - t, maxLong: Math.max(0, ...(await p.evaluate(() => window.__long))) };
  out.tabs.ajustes = await sw(/ajustes/i, 'main h1:has-text("Ajustes")');
  out.storagePanel = await p.evaluate(() => {
    const el = [...document.querySelectorAll('section,div')].find((e) => /Almacenamiento/.test(e.querySelector('h2,h3')?.textContent ?? ''));
    return el ? el.innerText.replace(/\s+/g, ' ').slice(0, 260) : null;
  });
  out.tabs.hud = await sw(/hud/i, 'main h1:has-text("HUD")');
  out.hudAfter = await heap();
  // escrituras: agua (serializa el store de días entero) y un peso
  await p.evaluate(() => (window.__long = []));
  t = Date.now();
  await p.getByRole('navigation', { name: 'Accesos rápidos' }).getByRole('button', { name: /\+250/ }).click();
  await p.waitForTimeout(1500);
  out.water = { ms: Date.now() - t, maxLong: Math.max(0, ...(await p.evaluate(() => window.__long))) };
  out.alerts = await p.evaluate(() => [...document.querySelectorAll('[role=alert],[role=status]')].map((e) => e.textContent.trim()).filter(Boolean).slice(0, 6));
  out.lsAfter = (await lsKB()).total;
  out.errs = errs;
  console.log(JSON.stringify(out, null, 1));
  await b.close();
})();
