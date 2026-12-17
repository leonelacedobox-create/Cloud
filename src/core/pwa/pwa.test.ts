import { describe, expect, it } from 'vitest';
import { installMethod, isIOS } from './install';
import { parseShortcut, stripShortcut } from './shortcuts';

describe('instalación', () => {
  it('detecta iOS (incluye iPad que se presenta como Mac)', () => {
    expect(isIOS('Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)')).toBe(true);
    expect(isIOS('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel', 5)).toBe(true);
    expect(isIOS('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel', 0)).toBe(false);
    expect(isIOS('Mozilla/5.0 (Linux; Android 15)')).toBe(false);
  });
  it('método por prioridad: instalada > aviso nativo > iOS > manual', () => {
    expect(installMethod({ standalone: true, hasPrompt: true, ios: true })).toBe('installed');
    expect(installMethod({ standalone: false, hasPrompt: true, ios: false })).toBe('prompt');
    expect(installMethod({ standalone: false, hasPrompt: false, ios: true })).toBe('ios');
    expect(installMethod({ standalone: false, hasPrompt: false, ios: false })).toBe('manual');
  });
});

describe('accesos directos', () => {
  it('lee ?go= válido', () => {
    expect(parseShortcut('?go=run')).toBe('run');
    expect(parseShortcut('?x=1&go=craving')).toBe('craving');
    expect(parseShortcut('?go=hack')).toBeNull();
    expect(parseShortcut('')).toBeNull();
  });
  it('limpia la URL', () => {
    expect(stripShortcut('https://u.github.io/Cloud/?go=run')).toBe('/Cloud/');
    expect(stripShortcut('https://u.github.io/Cloud/?a=1&go=run#x')).toBe('/Cloud/?a=1#x');
  });
});
