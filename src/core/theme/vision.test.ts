import { describe, expect, it } from 'vitest';
import { contrast, deltaE, luminance } from './contrast';
import { THEMES } from './themes';
import { effectiveVision, inNightWindow, isVisionMode, liftTo, nightWindow, VISION_KEYS, visionVars } from './vision';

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

describe('modo nocturno', () => {
  it.each(THEMES)('$id: oscuro pero legible (AA) y cada color con su tono', (t) => {
    const v = visionVars('night', t);
    const bg = v['--color-panel']!;
    expect(luminance(v['--color-ink']!)).toBeLessThanOrEqual(0.42); // no encandila
    for (const k of ['--color-ink', '--color-dim', '--color-alert', '--color-ok', '--color-active', '--color-brand']) expect(contrast(v[k]!, bg)).toBeGreaterThanOrEqual(4.5);
    expect(deltaE(v['--color-alert']!, '#ff2a2a')).toBeLessThan(15);
    expect(deltaE(v['--color-ok']!, v['--color-alert']!)).toBeGreaterThan(30);
    expect(deltaE(v['--color-active']!, v['--color-alert']!)).toBeGreaterThan(15);
    expect(Object.keys(v).every((k) => (VISION_KEYS as readonly string[]).includes(k))).toBe(true);
  });

  it('ventana automática: una hora antes de acostarse hasta las 6:30', () => {
    expect(nightWindow('23:00')).toEqual({ from: '22:00', to: '06:30' });
    expect(nightWindow('00:30')).toEqual({ from: '23:30', to: '06:30' });
    const at = (h: number, m = 0) => new Date(2026, 0, 1, h, m);
    expect(inNightWindow(at(21, 59), '23:00')).toBe(false);
    expect(inNightWindow(at(22, 0), '23:00')).toBe(true);
    expect(inNightWindow(at(3), '23:00')).toBe(true);
    expect(inNightWindow(at(6, 30), '23:00')).toBe(false);
    expect(effectiveVision('normal', true, at(23), '23:00')).toBe('night');
    expect(effectiveVision('normal', false, at(23), '23:00')).toBe('normal');
    expect(effectiveVision('solar', true, at(23), '23:00')).toBe('solar');
    expect(effectiveVision('normal', true, at(12), '23:00')).toBe('normal');
  });
});
