// Arma licencia.js (para la app) y la carpeta www/ que se mete dentro del APK.
import * as esbuild from 'esbuild';
import fs from 'node:fs';

await esbuild.build({
  entryPoints: ['src/licencia-app.js'],
  bundle: true, minify: true, format: 'iife', target: 'es2019',
  outfile: 'licencia.js', legalComments: 'none',
});

const FILES = ['index.html', 'app.js', 'licencia.js', 'style.css', 'manifest.webmanifest',
  'icon-192.png', 'icon-512.png', 'icon-maskable-512.png', 'apple-touch-icon.png'];
fs.rmSync('www', { recursive: true, force: true });
fs.mkdirSync('www');
for (const f of FILES) fs.copyFileSync(f, 'www/' + f);
console.log('licencia.js y www/ listos');
