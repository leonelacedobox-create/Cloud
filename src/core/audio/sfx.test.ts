import { describe, expect, it } from 'vitest';
import { HAPTIC, SFX, SFX_KINDS, sfxMs } from './sfx';

describe('sfx', () => {
  it('cada tipo tiene sonido y vibración', () => {
    for (const k of SFX_KINDS) {
      expect(SFX[k].length).toBeGreaterThan(0);
      expect(HAPTIC[k]).toBeDefined();
    }
  });
  it('sonidos cortos: click < 30 ms, todo < 500 ms', () => {
    expect(sfxMs('tap')).toBeLessThan(30);
    for (const k of SFX_KINDS) expect(sfxMs(k)).toBeLessThan(500);
  });
  it('volumen contenido (≤ 0.15) y frecuencias audibles', () => {
    for (const k of SFX_KINDS)
      for (const t of SFX[k]) {
        expect(t.vol ?? 0.12).toBeLessThanOrEqual(0.15);
        expect(t.f).toBeGreaterThanOrEqual(100);
        expect(t.f).toBeLessThanOrEqual(4000);
      }
  });
  it('el logro sube, el error baja', () => {
    const s = SFX.success.map((t) => t.f);
    expect([...s].sort((a, b) => a - b)).toEqual(s);
    expect(SFX.error[0]!.to).toBeLessThan(SFX.error[0]!.f);
  });
});
