// uso: npm run build && npx vite preview --port 4173, y en otra terminal:
//   node scripts/stress/run.cjs /tmp/s500.json 4   (4 = CPU 4× más lenta; requiere playwright)
const fs = require('fs');
const { chromium, devices } = require('playwright');
const seed = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const THR = +(process.argv[3] ?? 4);
(async () => {
  const b = await chromium.launch();
  const ctx = await b.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1 });
  await ctx.addInitScript((s) => {
    if (!localStorage.getItem('dos:seeded')) { for (const [k, v] of Object.entries(s)) localStorage.setItem(k, JSON.stringify(v)); localStorage.setItem('dos:seeded', '1'); }
    window.__long = []; new PerformanceObserver((l) => l.getEntries().forEach((e) => window.__long.push(Math.round(e.duration)))).observe({ type: 'longtask', buffered: true });
  }, seed);
  const p = await ctx.newPage(); const errs = []; p.on('pageerror', (e) => errs.push(e.message)); p.on('console', (m) => m.type() === 'error' && errs.push(m.text()));
  const cdp = await ctx.newCDPSession(p);
  await cdp.send('Performance.enable');
  // primera carga: siembra (sin medir) y espera el cierre de días
  await p.goto('http://localhost:4173/'); await p.waitForTimeout(4000);
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: THR });
  const out = { throttle: THR };
  const t0 = Date.now();
  await p.reload(); await p.getByText('Estado de misión').first().waitFor(); out.bootToHudMs = Date.now() - t0;
  await p.waitForTimeout(3000);
  out.longTasksBoot = await p.evaluate(() => window.__long.slice());
  const heap = async () => { const m = (await cdp.send('Performance.getMetrics')).metrics; const g = (n) => m.find((x) => x.name === n)?.value; return { heapMB: +(g('JSHeapUsedSize') / 1048576).toFixed(1), nodes: g('Nodes') }; };
  out.hud = await heap();
  out.lsKB = await p.evaluate(() => { let t = 0; const per = {}; for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); const n = (k.length + localStorage.getItem(k).length) * 2; t += n; per[k] = Math.round(n / 1024); } return { total: Math.round(t / 1024), per }; });
  const nav = p.getByRole('navigation').last();
  const sw = async (name, sel) => { await p.evaluate(() => (window.__long = [])); const t = Date.now(); await nav.getByRole('button', { name }).click(); await p.locator(sel).first().waitFor(); await p.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)))); return { ms: Date.now() - t, long: await p.evaluate(() => window.__long.slice()) }; };
  out.tabs = {};
  out.tabs.peso = await sw(/peso/i, 'main h1:has-text("Peso")');
  out.tabs.historial = await sw(/historial/i, 'main h1:has-text("Historial")');
  out.historyDom = await p.evaluate(() => ({ items: document.querySelectorAll('main li').length, nodes: document.querySelectorAll('main *').length }));
  await p.evaluate(() => (window.__long = []));
  let t = Date.now(); await p.getByRole('radio', { name: /Análisis/i }).click(); await p.getByText('Evolución de ritmo').first().waitFor(); await p.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
  out.analysis = { ms: Date.now() - t, long: await p.evaluate(() => window.__long.slice()) };
  const cal = p.getByRole('radio', { name: /Calendario/i });
  if (await cal.count()) { await p.evaluate(() => (window.__long = [])); t = Date.now(); await cal.click(); await p.waitForTimeout(50); await p.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)))); out.calendar = { ms: Date.now() - t, long: await p.evaluate(() => window.__long.slice()) }; }
  out.tabs.ajustes = await sw(/ajustes/i, 'main h1:has-text("Ajustes")');
  out.tabs.hud = await sw(/hud/i, 'main h1:has-text("HUD")');
  out.hudAfter = await heap();
  // escritura: +250 ml (store de días entero se serializa)
  await p.evaluate(() => (window.__long = []));
  t = Date.now(); await p.getByRole('navigation', { name: 'Accesos rápidos' }).getByRole('button', { name: /\+250/ }).click(); await p.waitForTimeout(400);
  out.water = { ms: Date.now() - t, long: await p.evaluate(() => window.__long.slice()) };
  // abrir detalle de la carrera más vieja (ruta larga) desde historial
  await nav.getByRole('button', { name: /historial/i }).click(); await p.waitForTimeout(300);
  const r = p.getByRole('radio', { name: /Carreras|Lista/i }); if (await r.count()) await r.first().click();
  await p.waitForTimeout(300);
  await p.evaluate(() => (window.__long = []));
  t = Date.now(); await p.locator('main li button').first().click(); await p.waitForTimeout(1500);
  out.runDetail = { ms: Date.now() - t, long: await p.evaluate(() => window.__long.slice()) };
  out.errs = errs;
  console.log(JSON.stringify(out));
  await b.close();
})();
