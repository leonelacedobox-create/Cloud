// Genera los PNG de la PWA a partir de public/icon.svg y public/icon-maskable.svg.
// Uso: node scripts/gen-icons.cjs   (requiere Playwright con Chromium)
const { chromium } = require('playwright');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');

const PUB = join(__dirname, '..', 'public');
const JOBS = [
  ['icon.svg', 'icons/icon-192.png', 192],
  ['icon.svg', 'icons/icon-512.png', 512],
  ['icon-maskable.svg', 'icons/maskable-512.png', 512],
  ['icon-maskable.svg', 'icons/maskable-192.png', 192],
  ['icon.svg', 'icons/apple-touch-icon.png', 180],
];

(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ deviceScaleFactor: 1 });
  for (const [src, out, n] of JOBS) {
    const svg = readFileSync(join(PUB, src), 'utf8');
    await p.setViewportSize({ width: n, height: n });
    await p.setContent(`<html><body style="margin:0;background:#000"><img width="${n}" height="${n}" src="data:image/svg+xml;base64,${Buffer.from(svg).toString('base64')}"></body></html>`);
    await p.waitForLoadState('load');
    await p.screenshot({ path: join(PUB, out), clip: { x: 0, y: 0, width: n, height: n } });
    console.log('✔', out, `${n}×${n}`);
  }
  await b.close();
})();
