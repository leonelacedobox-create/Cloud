const fs = require('fs'); const { chromium, devices } = require('playwright');
const seed = process.argv[2] ? JSON.parse(fs.readFileSync(process.argv[2], 'utf8')) : {};
// uso: node idle.cjs <seed.json>  (TAB=peso|historial|ajustes, INJECT=1 agrega una alerta parpadeante; URL por defecto :4173)
const URL = process.env.URL || 'http://localhost:4173/';
(async () => {
  const b = await chromium.launch(); const ctx = await b.newContext({ ...devices['iPhone 13'], deviceScaleFactor: 1, serviceWorkers: 'block' });
  await ctx.addInitScript((s) => { if (!localStorage.getItem('dos:seeded')) { for (const [k, v] of Object.entries(s)) localStorage.setItem(k, JSON.stringify(v)); localStorage.setItem('dos:seeded', '1'); } }, seed);
  const p = await ctx.newPage(); const cdp = await ctx.newCDPSession(p); await cdp.send('Performance.enable');
  await p.goto(URL); await p.waitForTimeout(3000); await p.reload(); await p.getByText('Estado de misión').first().waitFor();
  const tab = process.env.TAB; if (tab) { await p.getByRole('navigation').last().getByRole('button', { name: new RegExp(tab, 'i') }).click(); }
  if (process.env.INJECT) await p.evaluate(() => { const e = document.createElement('p'); e.className = 'animate-blink bg-alert p-2 text-alert'; e.textContent = 'Moroso'; document.querySelector('main').prepend(e); });
  await p.waitForTimeout(5000);
  const get = async () => Object.fromEntries((await cdp.send('Performance.getMetrics')).metrics.map((x) => [x.name, x.value]));
  const a = await get(); await p.waitForTimeout(5000); const z = await get();
  const d = (k, f = 1000) => Math.round((z[k] - a[k]) * f) ;
  console.log(JSON.stringify({ tab: tab || 'hud', per5s: { styleCount: d('RecalcStyleCount', 1), layoutCount: d('LayoutCount', 1), styleMs: d('RecalcStyleDuration'), layoutMs: d('LayoutDuration'), scriptMs: d('ScriptDuration'), taskMs: d('TaskDuration') } }));
  const anims = await p.evaluate(() => document.getAnimations().map((x) => `${x.animationName || x.constructor.name} on ${x.effect?.target?.tagName}.${String(x.effect?.target?.className).slice(0, 60)}`));
  console.log('running animations:', anims.length, anims.slice(0, 8));
  await b.close();
})();
