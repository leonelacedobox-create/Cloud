/// <reference types="vitest/config" />
import { readFileSync } from 'node:fs';
import { fileURLToPath, URL } from 'node:url';
import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';
import { serviceWorker } from './vite.sw';

// Fuente única de verdad de la versión: package.json
const pkg = JSON.parse(readFileSync(new URL('./package.json', import.meta.url), 'utf8')) as {
  version: string;
  /** campaña de desarrollo: cada una cuenta 0.0.1 → 0.0.99 de nuevo (ver src/core/campaign) */
  campaign?: number;
};

/**
 * Precarga la tipografía: sin esto llegaba después del primer layout y obligaba a maquetar toda la pantalla de
 * nuevo («Fonts changed», ~110 ms a CPU ×4 con historial grande). crossorigin: las fuentes se piden en modo CORS.
 */
function fontPreload(): Plugin {
  return {
    name: 'dos-font-preload',
    apply: 'build',
    transformIndexHtml: {
      order: 'post',
      handler(_html, ctx) {
        const font = Object.keys(ctx.bundle ?? {}).find((f) => /jetbrains-mono-latin-wght-normal[^/]*\.woff2$/.test(f));
        return font ? [{ tag: 'link', attrs: { rel: 'preload', href: `./${font}`, as: 'font', type: 'font/woff2', crossorigin: '' }, injectTo: 'head-prepend' }] : [];
      },
    },
  };
}

export default defineConfig({
  base: './',
  plugins: [react(), tailwindcss(), fontPreload(), serviceWorker(fileURLToPath(new URL('./src/sw/sw.ts', import.meta.url)), pkg.version)],
  define: {
    __APP_VERSION__: JSON.stringify(pkg.version),
    __APP_CAMPAIGN__: JSON.stringify(pkg.campaign ?? 1),
  },
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  test: {
    environment: 'node',
    include: ['src/**/*.test.ts', 'src/**/*.test.tsx'],
  },
});
