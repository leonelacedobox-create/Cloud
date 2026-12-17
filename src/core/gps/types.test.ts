import { describe, expect, it } from 'vitest';
import { fixTime, fromPosition, MAX_CLOCK_SKEW_MS } from './types';

const pos = (timestamp: number, speed: number | null = null) =>
  ({ coords: { latitude: -34.6, longitude: -58.4, accuracy: 7, altitude: null, speed }, timestamp }) as unknown as GeolocationPosition;

describe('hora de la lectura', () => {
  const now = 1_766_000_000_000;
  it('usa la del GPS si es creíble (atrasos normales de 1–2 s)', () => {
    expect(fixTime(now - 1_500, now)).toBe(now - 1_500);
    expect(fixTime(now - MAX_CLOCK_SKEW_MS, now)).toBe(now - MAX_CLOCK_SKEW_MS);
  });
  it('relojes desfasados o en otra unidad: la del teléfono', () => {
    expect(fixTime(now - 86_400_000, now)).toBe(now); // un día atrás
    expect(fixTime(now + 3_600_000, now)).toBe(now); // una hora adelante
    expect(fixTime(now * 1000, now)).toBe(now); // microsegundos
    expect(fixTime(0, now)).toBe(now);
    expect(fixTime(Number.NaN, now)).toBe(now);
  });
  it('fromPosition normaliza y descarta velocidades inválidas', () => {
    expect(fromPosition(pos(now - 86_400_000, -1), now)).toEqual({ lat: -34.6, lon: -58.4, t: now, acc: 7, alt: null, speed: null });
    expect(fromPosition(pos(now - 800, 3.2), now).t).toBe(now - 800);
  });
});
