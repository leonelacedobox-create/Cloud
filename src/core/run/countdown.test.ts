import { describe, expect, it } from 'vitest';
import { countdown, crossedMark, kmMark, markPhrase, onKm } from './countdown';

describe('cuenta regresiva', () => {
  it('restante y llegada al ritmo actual', () => {
    expect(countdown(5000, 3800, 300)).toEqual({ remainingM: 1200, etaMs: 360_000, done: false });
    expect(countdown(5000, 5100, 300)).toEqual({ remainingM: 0, etaMs: 0, done: true });
    expect(countdown(5000, 100, null).etaMs).toBeNull();
  });
  it('marcas cruzadas', () => {
    expect(crossedMark(1010, 995, 5000)).toBe(1000);
    expect(crossedMark(995, 990, 5000)).toBeNull();
    expect(crossedMark(520, 180, 5000)).toBe(200); // cruzó 500 y 200: la más chica
    expect(crossedMark(1010, 990, 800)).toBeNull(); // meta más corta que la marca
    expect(crossedMark(510, 490, 800)).toBe(500);
  });
  it('frases', () => {
    expect(markPhrase(1000)).toBe('Falta 1 kilómetro. No aflojes.');
    expect(markPhrase(500)).toBe('Faltan 500 metros.');
    expect(markPhrase(100)).toBe('Últimos 100 metros. Todo.');
  });
});

describe('cuenta regresiva y aviso por km', () => {
  it('detecta marcas que caen en km enteros', () => {
    expect(onKm(5000, 1000)).toBe(true);
    expect(onKm(5000, 500)).toBe(false);
    expect(onKm(5500, 500)).toBe(true);
    expect(onKm(1000, 1000)).toBe(false);
    expect(kmMark(5000, 4)).toBe(1000);
    expect(kmMark(5500, 5)).toBe(500);
    expect(kmMark(5000, 3)).toBeNull();
  });
});
