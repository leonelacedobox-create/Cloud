import { describe, expect, it } from 'vitest';
import { kmAnnouncement, lapAnnouncement, spokenPace } from './announce';

describe('anuncios', () => {
  it('ritmo hablado', () => {
    expect(spokenPace(340)).toBe('5 minutos 40');
    expect(spokenPace(360)).toBe('6 minutos');
  });
  it('texto por km', () => {
    const sp = { km: 2, atMs: 680_000, durationMs: 340_000 };
    expect(kmAnnouncement(sp, null)).toBe('Kilómetro 2. Ritmo: 5 minutos 40.');
    expect(kmAnnouncement(sp, 300)).toContain('aflojando');
    expect(kmAnnouncement(sp, 360)).toContain('Sostenelo');
  });
});

describe('aviso de vuelta', () => {
  it('dice número, tiempo y ritmo', () => {
    expect(lapAnnouncement(3, 105_000, 250)).toBe('Vuelta 3. 1 minuto 45. Ritmo: 4 minutos 10.');
    expect(lapAnnouncement(1, 45_000, null)).toBe('Vuelta 1. 45 segundos.');
    expect(lapAnnouncement(2, 120_000, 300)).toBe('Vuelta 2. 2 minutos. Ritmo: 5 minutos.');
  });
});
