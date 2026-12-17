import { describe, expect, it } from 'vitest';
import { contrast, deltaE } from './contrast';
import { THEMES } from './themes';
import { isVisionMode, liftTo, VISION_KEYS, visionVars } from './vision';

const BASE = { '--color-alert': '#ff2a2a', '--color-ok': '#00ff66', '--color-active': '#ffb800' };

describe('modo solar', () => {
  it.each(THEMES)('$id: texto AAA, bordes visibles y colores con significado legibles', (t) => {
    const v = { ...BASE, '--color-brand': t.brand, ...visionVars('solar', t) } as Record<string, string>;
    const bg = v['--color-panel']!;
    expect(contrast(v['--color-ink']!, bg)).toBeGreaterThanOrEqual(7);
    expect(contrast(v['--color-dim']!, bg)).toBeGreaterThanOrEqual(7);
    expect(contrast(v['--color-mute']!, bg)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(v['--color-line']!, bg)).toBeGreaterThanOrEqual(3); // borde de componente (WCAG 1.4.11)
    for (const k of ['--color-alert', '--color-ok', '--color-active', '--color-brand']) expect(contrast(v[k]!, bg)).toBeGreaterThanOrEqual(6);
    // el rojo sigue siendo rojo
    expect(deltaE(v['--color-alert']!, BASE['--color-alert'])).toBeLessThan(8);
  });
  it('normal no pisa nada y las claves cubren todo lo que pisa solar', () => {
    expect(visionVars('normal', THEMES[0])).toEqual({});
    expect(Object.keys(visionVars('solar', THEMES[0])).every((k) => (VISION_KEYS as readonly string[]).includes(k))).toBe(true);
    expect(isVisionMode('solar')).toBe(true);
    expect(isVisionMode('sol')).toBe(false);
  });
});

describe('aclarar hasta contraste', () => {
  it('deja igual lo que ya alcanza y aclara lo que no', () => {
    expect(liftTo('#ffb800', '#000000', 6)).toBe('#ffb800');
    const c = liftTo('#ff2d6f', '#000000', 6);
    expect(contrast(c, '#000000')).toBeGreaterThanOrEqual(6);
    expect(deltaE(c, '#ff2d6f')).toBeLessThan(10);
  });
});
