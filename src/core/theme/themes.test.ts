import { describe, expect, it } from 'vitest';
import { contrast, deltaE } from './contrast';
import { isThemeId, themeOf, THEMES } from './themes';

const SEM = { alert: '#ff2a2a', ok: '#00ff66', active: '#ffb800', ink: '#e8e8e8', dim: '#8a8a8a' };

describe('temas', () => {
  it.each(THEMES)('$id: legible sobre negro y sobre su panel', (t) => {
    expect(contrast(t.brand, t.panel)).toBeGreaterThanOrEqual(4.5); // texto de marca sobre panel
    expect(contrast('#000000', t.brand)).toBeGreaterThanOrEqual(4.5); // texto negro sobre botón de marca
    for (const c of Object.values(SEM)) expect(contrast(c, t.panel)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(t.line, t.panel)).toBeGreaterThan(1.1); // el borde se ve
  });
  it.each(THEMES)('$id: la marca no se confunde con meta cumplida ni con déficit', (t) => {
    expect(deltaE(t.brand, SEM.ok)).toBeGreaterThanOrEqual(15);
    expect(deltaE(t.brand, SEM.alert)).toBeGreaterThanOrEqual(7);
    if (t.id !== 'tactico') expect(deltaE(t.brand, SEM.active)).toBeGreaterThanOrEqual(15);
  });
  it('ids', () => {
    expect(isThemeId('verde')).toBe(true);
    expect(isThemeId('rosa')).toBe(false);
    expect(themeOf('minimal').brand).toBe('#f2f2f2');
  });
  it('contraste de referencia', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(deltaE('#ffb800', '#ffb800')).toBe(0);
  });
});
