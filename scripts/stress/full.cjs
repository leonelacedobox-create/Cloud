// Almacenamiento lleno con historia larga (C2 0.0.97): 3 años + fotos al tope, cupo emulado de Safari casi agotado.
// Anota un peso y agua que no entran, libera lugar compactando rutas viejas y cierra la app: el peso tiene que quedar en disco.
// uso: npm run build && npx vite preview --port 4173, y en otra terminal:
//   npx tsx scripts/stress/long.ts 1095 /tmp/long3.json && node scripts/stress/full.cjs /tmp/long3.json
const fs = require('fs');
const { chromium, devices } = require('playwright');
const { makePhotos } = require('./photos.cjs');
const seed = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
// sin pesaje de hoy: el que se anota en la prueba agrega un registro (no reemplaza uno del mismo largo)
const ws = seed['dos:weights'].data;
seed['dos:weights'].data = ws.filter((w) => w.date !== ws.at(-1).date);
const URL = process.env.URL ?? 'http://localhost:4173/';
/** Chromium acepta 5.242.880 caracteres (clave + valor); se rellena con una clave ajena a la app hasta dejar FREE libres. */
const CHROMIUM_CHARS = 5 * 1024 * 1024;
const FREE = +(process.env.FREE ?? 0);

const results = [];
const ok = (cond, msg) => (results.push(`${cond ? 'OK ' : 'MAL'} ${msg}`), cond);

(async () => {
  const b = await chromium.launch();
  const ctx = await b.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1 });
  await ctx.addInitScript((s) => {
    // registro de escrituras fallidas: clave → último valor que no entró (se borra cuando una escritura entra)
    window.__failed = {};
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) {
      try {
        set.call(this, k, v);
        if (this === window.localStorage) delete window.__failed[k];
      } catch (e) {
        if (this === window.localStorage) (window.__failed[k] = v), (window.__fails = (window.__fails ?? 0) + 1), (window.__failLog = [...(window.__failLog ?? []), [Math.round(performance.now()), k]]);
        throw e;
      }
    };
    if (localStorage.getItem('dos:seeded')) return;
    for (const [k, v] of Object.entries(s)) localStorage.setItem(k, JSON.stringify(v));
    localStorage.setItem('dos:seeded', '1');
  }, seed);
  let p = await ctx.newPage();
  const errs = [];
  const watch = (pg) => pg.on('pageerror', (e) => errs.push(e.message));
  watch(p);
  await p.goto(URL);
  await p.getByText('Estado de misión').first().waitFor({ timeout: 60000 });
  await p.waitForTimeout(4000); // cierre de días y copia automática del día
  const days = Math.round((Date.now() - Date.parse(seed['dos:profile'].data.startDate)) / 864e5);
  await p.evaluate(makePhotos, { gallery: 20, days });
  const fill = (free) =>
    p.evaluate(
      ({ max, free }) => {
        localStorage.removeItem('zz:lleno');
        let t = 0;
        for (let i = 0; i < localStorage.length; i++) {
          const k = localStorage.key(i);
          t += k.length + localStorage.getItem(k).length;
        }
        localStorage.setItem('zz:lleno', 'x'.repeat(max - t - free - 'zz:lleno'.length));
        return t;
      },
      { max: CHROMIUM_CHARS, free },
    );
  await fill(FREE + 5000);
  await p.reload();
  await p.getByText('Estado de misión').first().waitFor({ timeout: 60000 });
  await p.waitForTimeout(2500);
  // con la app quieta, se deja el cupo justo
  const used = await fill(FREE);
  results.push(`--- app ${Math.round(used / 1024)} mil caracteres (${Math.round((used / (2.5 * 1048576)) * 100)} % del cupo de Safari), ${FREE} libres`);
  const lastKg = async (pg) => pg.evaluate(() => JSON.parse(localStorage.getItem('dos:weights')).data.at(-1).kg);
  const before = await lastKg(p);

  // 1) un peso que no entra
  await p.locator('button[aria-label="Registrar peso"]').last().click();
  await p.waitForTimeout(500);
  await p.getByRole('dialog').locator('input').first().fill('77,7');
  await p.getByRole('dialog').getByRole('button', { name: 'Registrar', exact: true }).click();
  await p.waitForTimeout(800);
  await p.getByRole('navigation', { name: 'Accesos rápidos' }).getByRole('button', { name: /\+250/ }).click();
  await p.waitForTimeout(2500);
  const failed = await p.evaluate(() => Object.keys(window.__failed));
  ok(failed.length > 0, `escrituras que no entran: ${failed.join(', ')} (peso en disco: ${await lastKg(p)})`);
  ok((await p.getByText('Almacenamiento lleno').count()) > 0, 'aviso «Almacenamiento lleno»');
  ok((await p.getByText('Copia de emergencia guardada').count()) > 0, 'aviso «Copia de emergencia guardada»');
  const f0 = await p.evaluate(() => window.__fails);
  await p.waitForTimeout(3000);
  const f1 = await p.evaluate(() => window.__fails);
  ok(f1 === f0, `sin reintentos en bucle con la app quieta (${f1 - f0} escrituras fallidas en 3 s)`);
  if (process.env.DBG) results.push(JSON.stringify(await p.evaluate(() => window.__failLog)));
  const sos = await p.evaluate(
    () =>
      new Promise((res) => {
        const r = indexedDB.open('dos-vault', 1);
        r.onsuccess = () => {
          const q = r.result.transaction('kv').objectStore('kv').getAllKeys();
          q.onsuccess = () => res(q.result.filter((k) => String(k).startsWith('sos:')).length);
        };
      }),
  );
  ok(sos > 0, `copia de emergencia en IndexedDB (${sos})`);

  // 2) liberar lugar: compactar rutas viejas
  await p.getByRole('navigation').last().getByRole('button', { name: /ajustes/i }).click();
  // los avisos quedan arriba (el de almacenamiento lleno no se va solo): se cierran con un toque, como haría uno
  for (const x of await p.getByRole('button', { name: /^Cerrar aviso/ }).all()) await x.click().catch(() => {});
  const btn = p.getByRole('button', { name: /Compactar \d+ carreras viejas/ });
  await btn.scrollIntoViewIfNeeded();
  const box = await btn.boundingBox();
  await p.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await p.mouse.down();
  await p.waitForTimeout(1600);
  await p.mouse.up();
  await p.waitForTimeout(800);
  const st = await p.getByText(/carreras compactadas|No se pudo guardar/).first().textContent().catch(() => null);
  ok(/compactadas/.test(st ?? ''), `compactar: ${st}`);
  await p.waitForTimeout(500);
  const pending = await p.evaluate(() => Object.keys(window.__failed));
  ok(pending.length === 0, `tras liberar lugar, sin tocar nada más, no queda nada sin escribir${pending.length ? `: siguen ${pending.join(', ')}` : ''}`);
  const want = await p.evaluate(() => ({ ...window.__failed }));
  const saved = (await p.getByText('Cambios guardados').count()) > 0;

  // 3) cerrar la app y volver a abrirla
  await p.close({ runBeforeUnload: true });
  p = await ctx.newPage();
  watch(p);
  await p.goto(URL);
  await p.locator('main h1').first().waitFor({ timeout: 15000 });
  ok((await p.getByText('Definí la misión').count()) === 0, 'abre con los datos (no cae al onboarding)');
  for (const [k, v] of Object.entries(want)) ok((await p.evaluate((k) => localStorage.getItem(k), k)) === v, `tras cerrar y abrir, ${k} quedó escrito`);
  ok((await lastKg(p)) === 77.7, `tras cerrar y abrir, el peso 77,7 está en disco (último: ${await lastKg(p)})`);
  ok(saved, 'aviso «Cambios guardados» al liberar lugar');
  ok(errs.length === 0, `sin errores de página ${errs.join(' | ')}`);
  console.log(results.join('\n'));
  await b.close();
})();
