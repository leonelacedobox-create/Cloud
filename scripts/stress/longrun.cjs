// uso: node longrun.cjs <seed.json> [segundos=7200] [cpu=4]  (con vite preview en :4173; MAPOFF=1 para medir sin mapa)
// Carrera de 2 h con GPS falso y reloj adelantado: costo por lectura, memoria, guardado anti-cierre y recuperación.
const fs = require('fs');
const { chromium, devices } = require('playwright');
const S = process.env.OUT || require('os').tmpdir();
const seed = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const SECS = +(process.argv[3] ?? 7200);
const THR = +(process.argv[4] ?? 4);
(async () => {
  const b = await chromium.launch();
  const ctx = await b.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1 });
  await ctx.route(/basemaps\.cartocdn\.com/, (r) => r.abort());
  await ctx.addInitScript((s) => {
    if (!localStorage.getItem('dos:seeded')) { for (const [k, v] of Object.entries(s)) localStorage.setItem(k, JSON.stringify(v)); localStorage.setItem('dos:seeded', '1'); }
    const rn = Date.now.bind(Date); window.__skew = +(sessionStorage.getItem('skew') ?? 0); Date.now = () => rn() + window.__skew;
    navigator.geolocation.watchPosition = (cb) => { window.__gps = cb; return 1; };
    navigator.geolocation.clearWatch = () => { window.__gps = null; };
    navigator.geolocation.getCurrentPosition = (cb) => cb({ coords: { latitude: -34.6037, longitude: -58.3816, accuracy: 6, altitude: null, speed: null, heading: null, altitudeAccuracy: null }, timestamp: Date.now() });
    window.__long = []; new PerformanceObserver((l) => l.getEntries().forEach((e) => window.__long.push(Math.round(e.duration)))).observe({ type: 'longtask', buffered: true });
  }, seed);
  const p = await ctx.newPage(); const errs = []; p.on('pageerror', (e) => errs.push(e.message)); p.on('console', (m) => m.type() === 'error' && !/ERR_FAILED|Failed to load/.test(m.text()) && errs.push(m.text()));
  const cdp = await ctx.newCDPSession(p); await cdp.send('Performance.enable');
  const heap = async () => { await cdp.send('HeapProfiler.collectGarbage'); const m = (await cdp.send('Performance.getMetrics')).metrics; return +(m.find((x) => x.name === 'JSHeapUsedSize').value / 1048576).toFixed(1); };
  await p.goto('http://localhost:4173/'); await p.waitForTimeout(2500);
  await p.getByRole('navigation').last().getByRole('button', { name: /correr/i }).click();
  await p.getByRole('button', { name: /Iniciar carrera/ }).click();
  await p.waitForFunction(() => !!window.__gps);
  await p.getByText('Tiempo').first().waitFor().catch(() => {});
  const out = { secs: SECS, throttle: THR, heapStart: await heap() };
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: THR });
  const t0 = Date.now(); const lsSizes = []; const batchMs = [];
  const CH = 300;
  for (let i0 = 0; i0 < SECS; i0 += CH) {
    const r = await p.evaluate(([i0, n]) => {
      const R = 6371008.8, lat0 = -34.6037, lon0 = -58.3816; let N = window.__N ?? 0, E = window.__E ?? 0;
      const a = performance.now();
      for (let i = i0; i < i0 + n; i++) {
        const v = 2.9 + 0.4 * Math.sin(i / 90), ang = i / 400; N += v * Math.cos(ang); E += v * Math.sin(ang);
        window.__skew += 1000;
        const lat = lat0 + ((N + (Math.random() - 0.5) * 2) / R) * 180 / Math.PI, lon = lon0 + ((E + (Math.random() - 0.5) * 2) / (R * Math.cos(lat0 * Math.PI / 180))) * 180 / Math.PI;
        window.__gps?.({ coords: { latitude: lat, longitude: lon, accuracy: 6, altitude: null, speed: v, heading: null, altitudeAccuracy: null }, timestamp: Date.now() });
      }
      window.__N = N; window.__E = E; sessionStorage.setItem('skew', String(window.__skew));
      return { ms: performance.now() - a, ls: (localStorage.getItem('dos:activeRun') ?? '').length };
    }, [i0, Math.min(CH, SECS - i0)]);
    await p.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
    batchMs.push(+(r.ms / CH).toFixed(3)); lsSizes.push(r.ls);
  }
  out.feedWallS = +((Date.now() - t0) / 1000).toFixed(1);
  // ritmo real en la hora 2: una lectura por segundo durante 12 s, midiendo tareas largas y trabajo de main thread
  if (process.env.MAPOFF) { await p.getByRole('button', { name: 'Mapa off' }).click(); await p.waitForTimeout(500); }
  await p.evaluate(() => (window.__long = []));
  const m0 = (await cdp.send('Performance.getMetrics')).metrics; const g0 = (n) => m0.find((x) => x.name === n).value;
  for (let k = 0; k < 12; k++) {
    await p.evaluate(() => { let N = window.__N, E = window.__E; N += 3; window.__N = N; window.__skew += 1000; const R = 6371008.8; window.__gps?.({ coords: { latitude: -34.6037 + (N / R) * 180 / Math.PI, longitude: -58.3816 + (E / (R * Math.cos(-34.6037 * Math.PI / 180))) * 180 / Math.PI, accuracy: 6, altitude: null, speed: 3, heading: null, altitudeAccuracy: null }, timestamp: Date.now() }); });
    await p.waitForTimeout(1000);
  }
  const m1 = (await cdp.send('Performance.getMetrics')).metrics; const g1 = (n) => m1.find((x) => x.name === n).value;
  out.steady = { longTasks: await p.evaluate(() => window.__long.slice()), scriptMsPerS: +(((g1('ScriptDuration') - g0('ScriptDuration')) * 1000) / 12).toFixed(1), layoutMsPerS: +(((g1('LayoutDuration') - g0('LayoutDuration')) * 1000) / 12).toFixed(1), taskMsPerS: +(((g1('TaskDuration') - g0('TaskDuration')) * 1000) / 12).toFixed(1) };
  out.perFixMsFirst = batchMs.slice(0, 3); out.perFixMsLast = batchMs.slice(-3);
  const longs = await p.evaluate(() => window.__long.slice()); out.longTasks = { n: longs.length, max: Math.max(0, ...longs) };
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
  out.heapEnd = await heap();
  out.activeRunKB = Math.round(lsSizes[lsSizes.length - 1] * 2 / 1024);
  out.hud = (await p.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 220);
  await p.screenshot({ path: S + '/gps90-live.png' });
  // cierre forzado: recargar = el sistema mató la pestaña
  await p.reload(); await p.waitForTimeout(2500);
  out.recovered = (await p.locator('main').innerText()).replace(/\s+/g, ' ').slice(0, 260);
  await p.screenshot({ path: S + '/gps90-recovered.png' });
  const fin = p.getByRole('button', { name: /Finalizar/ }); await fin.scrollIntoViewIfNeeded(); const bx = await fin.boundingBox();
  await p.mouse.move(bx.x + bx.width / 2, bx.y + bx.height / 2); await p.mouse.down(); await p.waitForTimeout(2300); await p.mouse.up(); await p.waitForTimeout(800);
  out.saved = await p.evaluate(() => { const d = JSON.parse(localStorage.getItem('dos:runs')).data; const r = d[d.length - 1]; return { km: +(r.distanceM / 1000).toFixed(2), min: +(r.durationMs / 60000).toFixed(1), splits: r.splitsMs.length, routeChars: r.route.reduce((a, s) => a + s.length, 0), best5k: r.best5kMs, active: localStorage.getItem('dos:activeRun') }; });
  out.errs = errs;
  console.log(JSON.stringify(out, null, 1));
  await b.close();
})();
