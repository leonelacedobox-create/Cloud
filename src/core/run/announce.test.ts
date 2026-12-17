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
    // rotan por km: el 2 dice la primera, el 3 la segunda (con los segundos reales)
    expect(kmAnnouncement(sp, 300)).toBe('Kilómetro 2. Ritmo: 5 minutos 40. Estás aflojando. Apretá.');
    expect(kmAnnouncement(sp, 360)).toContain('Sostenelo');
    expect(kmAnnouncement({ ...sp, km: 3 }, 300)).toBe('Kilómetro 3. Ritmo: 5 minutos 40. 40 segundos más lento que tu promedio. Despertate.');
    expect(kmAnnouncement({ ...sp, km: 3 }, 360)).toContain('20 segundos más rápido');
    expect(kmAnnouncement(sp, 330)).toBe('Kilómetro 2. Ritmo: 5 minutos 40.');
  });
  it('usa las frases propias que se le pasen', () => {
    const sp = { km: 2, atMs: 680_000, durationMs: 340_000 };
    expect(kmAnnouncement(sp, 300, { slow: ['Lento por {seg}. Movete.'], fast: [] })).toBe('Kilómetro 2. Ritmo: 5 minutos 40. Lento por 40. Movete.');
    expect(kmAnnouncement(sp, 360, { slow: [], fast: [] })).toBe('Kilómetro 2. Ritmo: 5 minutos 40.');
  });
});

describe('aviso de vuelta', () => {
  it('dice número, tiempo y ritmo', () => {
    expect(lapAnnouncement(3, 105_000, 250)).toBe('Vuelta 3. 1 minuto 45. Ritmo: 4 minutos 10.');
    expect(lapAnnouncement(1, 45_000, null)).toBe('Vuelta 1. 45 segundos.');
    expect(lapAnnouncement(2, 120_000, 300)).toBe('Vuelta 2. 2 minutos. Ritmo: 5 minutos.');
  });
});
