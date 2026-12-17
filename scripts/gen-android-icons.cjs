// Íconos de la app Android a partir de public/icon-maskable.svg (el mismo de la PWA).
// Uso: node scripts/gen-android-icons.cjs   (requiere Playwright con Chromium)
// Ícono adaptativo (Android 8+): el SVG maskable ocupa la zona visible (72 de 108 dp) del primer plano; el fondo es negro.
const { chromium } = require('playwright');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');

const ROOT = join(__dirname, '..');
const RES = join(ROOT, 'android/app/src/main/res');
const svg = readFileSync(join(ROOT, 'public/icon-maskable.svg'));
const src = `data:image/svg+xml;base64,${svg.toString('base64')}`;
const DENS = { mdpi: 1, hdpi: 1.5, xhdpi: 2, xxhdpi: 3, xxxhdpi: 4 };

(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ deviceScaleFactor: 1 });
  const shot = async (n, html, out, transparent = false) => {
    await p.setViewportSize({ width: n, height: n });
    await p.setContent(`<html><body style="margin:0;background:${transparent ? 'transparent' : '#000'}">${html}</body></html>`);
    await p.waitForLoadState('load');
    await p.screenshot({ path: out, clip: { x: 0, y: 0, width: n, height: n }, omitBackground: transparent });
  };
  for (const [d, k] of Object.entries(DENS)) {
    const fg = Math.round(108 * k);
    const inner = Math.round(72 * k);
    const off = (fg - inner) / 2;
    await shot(fg, `<img width="${inner}" height="${inner}" style="position:absolute;left:${off}px;top:${off}px" src="${src}">`, join(RES, `mipmap-${d}/ic_launcher_foreground.png`), true);
    const n = Math.round(48 * k);
    await shot(n, `<img width="${n}" height="${n}" src="${src}">`, join(RES, `mipmap-${d}/ic_launcher.png`));
    await shot(n, `<img width="${n}" height="${n}" style="border-radius:50%" src="${src}">`, join(RES, `mipmap-${d}/ic_launcher_round.png`), true);
    console.log('✔', d, `${fg}/${n}px`);
  }
  await b.close();
})();
