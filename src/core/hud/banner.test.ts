import { describe, expect, it } from 'vitest';
import { bannerStats, cleanBannerText, isBannerTint } from './banner';

describe('banner de misión', () => {
  it('limpia el texto y respeta el tope', () => {
    expect(cleanBannerText('  Operación\n\n  verano  ', 28)).toBe('Operación verano ');
    expect(cleanBannerText('x'.repeat(40), 28)).toHaveLength(28);
  });
  it('día de misión, días y kg que faltan', () => {
    expect(bannerStats({ start: '2026-01-01', today: '2026-01-10', deadline: '2026-03-01', startKg: 100, currentKg: 96.04, targetKg: 90 })).toEqual({ day: 10, daysLeft: 50, leftKg: 6, pct: expect.closeTo(0.396, 3) });
    expect(bannerStats({ start: '2026-01-01', today: '2026-04-01', deadline: '2026-03-01', startKg: 100, currentKg: 89, targetKg: 90 })).toMatchObject({ daysLeft: 0, leftKg: 0, pct: 1 });
  });
  it('tintes válidos', () => {
    expect(isBannerTint('mono')).toBe(true);
    expect(isBannerTint('azul')).toBe(false);
  });
});
