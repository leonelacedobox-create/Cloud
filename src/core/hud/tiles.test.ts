import { describe, expect, it } from 'vitest';
import { HUD_MODULES } from './layout';
import { DEFAULT_TILES, parseTiles, setTile, TILE_IDS, TILE_MODULE } from './tiles';

describe('tablero principal', () => {
  it('siempre 4 distintas y válidas', () => {
    expect(parseTiles(undefined)).toEqual(DEFAULT_TILES);
    expect(parseTiles(['sleep', 'sleep', 'nope', 'water'])).toEqual(['sleep', 'water', 'kcal', 'deviation']);
    expect(parseTiles(['a', 'b', 'c', 'd', 'e'])).toEqual(DEFAULT_TILES);
    expect(parseTiles(['pain', 'load', 'sleep', 'water', 'steps'])).toEqual(['pain', 'load', 'sleep', 'water']);
  });
  it('elegir una que ya está las intercambia', () => {
    expect(setTile(['kcal', 'deviation', 'streak', 'kmWeek'], 0, 'streak')).toEqual(['streak', 'deviation', 'kcal', 'kmWeek']);
    expect(setTile(['kcal', 'deviation', 'streak', 'kmWeek'], 3, 'sleep')).toEqual(['kcal', 'deviation', 'streak', 'sleep']);
  });
  it('cada casilla salta a un módulo que existe', () => {
    const ids = new Set(HUD_MODULES.map((m) => m.id));
    for (const t of TILE_IDS) {
      const m = TILE_MODULE[t];
      if (m) expect(ids.has(m)).toBe(true);
    }
  });
});
