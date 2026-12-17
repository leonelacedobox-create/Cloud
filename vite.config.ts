/// <reference types="vitest/config" />
import { readFileSync } from 'node:fs';
import { fileURLToPath, URL } from 'node:url';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';
import { serviceWorker } from './vite.sw';

// Fuente única de verdad de la versión: package.json
const pkg = JSON.parse(readFileSync(new URL('./package.json', import.meta.url), 'utf8')) as {
  version: string;
  /** campaña de desarrollo: cada una cuenta 0.0.1 → 0.0.99 de nuevo (ver src/core/campaign) */
  campaign?: number;
};

export default defineConfig({
  base: './',
  plugins: [react(), tailwindcss(), serviceWorker(fileURLToPath(new URL('./src/sw/sw.ts', import.meta.url)), pkg.version)],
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
