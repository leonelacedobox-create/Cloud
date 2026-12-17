import { describe, expect, it } from 'vitest';
import { kmAnnouncement, spokenPace } from './announce';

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
