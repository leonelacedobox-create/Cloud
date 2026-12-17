import { describe, expect, it } from 'vitest';
import { ACCENTS, isAccentId, withAccent } from './accents';
import { contrast, deltaE } from './contrast';
import { THEMES } from './themes';
import { visionVars } from './vision';

const SEM = { alert: '#ff2a2a', ok: '#00ff66', active: '#ffb800', water: '#1e8bff' };
const real = ACCENTS.filter((a) => a.hex !== null);

describe('acentos', () => {
  it.each(real)('$id: legible sobre todos los paneles y con texto negro encima', (a) => {
    for (const t of THEMES) expect(contrast(a.hex!, t.panel)).toBeGreaterThanOrEqual(4.5);
    expect(contrast('#000000', a.hex!)).toBeGreaterThanOrEqual(4.5);
  });
  it.each(real)('$id: no se confunde con meta, déficit ni hidratación', (a) => {
    expect(deltaE(a.hex!, SEM.ok)).toBeGreaterThanOrEqual(15);
    expect(deltaE(a.hex!, SEM.alert)).toBeGreaterThanOrEqual(15);
    expect(deltaE(a.hex!, SEM.water)).toBeGreaterThanOrEqual(15);
    if (a.id !== 'ambar') expect(deltaE(a.hex!, SEM.active)).toBeGreaterThanOrEqual(15);
  });
  it.each(real)('$id: sigue legible en nocturno', (a) => {
    for (const t of THEMES) {
      const v = visionVars('night', withAccent(t, a.id));
      expect(contrast(v['--color-brand']!, v['--color-panel']!)).toBeGreaterThanOrEqual(4.5);
    }
  });
  it('del tema deja la marca del tema', () => {
    expect(withAccent(THEMES[1], 'theme').brand).toBe(THEMES[1].brand);
    expect(withAccent(THEMES[1], 'cian').brand).toBe('#00e5ff');
    expect(isAccentId('cian')).toBe(true);
    expect(isAccentId('rosa')).toBe(false);
  });
});
