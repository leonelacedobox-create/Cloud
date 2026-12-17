import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const PUB = join(process.cwd(), 'public');
const m = JSON.parse(readFileSync(join(PUB, 'manifest.webmanifest'), 'utf8')) as {
  name: string;
  short_name: string;
  start_url: string;
  scope: string;
  display: string;
  background_color: string;
  theme_color: string;
  icons: { src: string; sizes: string; type: string; purpose: string }[];
  shortcuts?: { url: string; name: string }[];
};

const pngSize = (file: string): [number, number] => {
  const b = readFileSync(file);
  return [b.readUInt32BE(16), b.readUInt32BE(20)];
};

describe('manifest PWA', () => {
  it('instalable: nombre, standalone, rutas relativas, negro absoluto', () => {
    expect(m.name).toBe('DEFICIT//OS');
    expect(m.short_name.length).toBeLessThanOrEqual(12);
    expect(m.display).toBe('standalone');
    expect(m.start_url.startsWith('./')).toBe(true);
    expect(m.scope).toBe('./');
    expect(m.background_color).toBe('#000000');
    expect(m.theme_color).toBe('#000000');
  });
  it('íconos 192 y 512 (any + maskable) existen con su tamaño real', () => {
    for (const size of ['192x192', '512x512'])
      for (const purpose of ['any', 'maskable']) expect(m.icons.some((i) => i.sizes === size && i.purpose === purpose)).toBe(true);
    for (const i of m.icons) {
      const f = join(PUB, i.src);
      expect(existsSync(f), i.src).toBe(true);
      if (i.type === 'image/png') expect(pngSize(f).join('x')).toBe(i.sizes);
    }
  });
  it('accesos directos válidos y relativos', async () => {
    const { parseShortcut } = await import('./shortcuts');
    expect(m.shortcuts?.length).toBeGreaterThanOrEqual(3);
    for (const sc of m.shortcuts ?? []) {
      expect(sc.url.startsWith('./?')).toBe(true);
      expect(parseShortcut(sc.url.slice(2))).not.toBeNull();
    }
  });
  it('apple-touch-icon 180', () => expect(pngSize(join(PUB, 'icons/apple-touch-icon.png'))).toEqual([180, 180]));
  it('index.html enlaza manifest e ícono iOS', () => {
    const html = readFileSync(join(process.cwd(), 'index.html'), 'utf8');
    expect(html).toContain('rel="manifest" href="./manifest.webmanifest"');
    expect(html).toContain('rel="apple-touch-icon"');
  });
});
