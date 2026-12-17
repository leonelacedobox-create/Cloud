import { describe, expect, it } from 'vitest';
import { DEFAULT_HUD, foodAction, foodIdOf, isHudActionId, parseHudActions, toggleHudAction } from './actions';

describe('accesos rápidos del HUD', () => {
  it('ids válidos', () => {
    expect(isHudActionId('water250')).toBe(true);
    expect(isHudActionId('food:egg')).toBe(true);
    expect(isHudActionId('food:')).toBe(false);
    expect(isHudActionId('food:<script>')).toBe(false);
    expect(isHudActionId('nuke')).toBe(false);
    expect(foodIdOf(foodAction('s-12'))).toBe('s-12');
    expect(foodIdOf('run')).toBeNull();
  });
  it('parse: filtra, deduplica, topea; lo raro vuelve al default', () => {
    expect(parseHudActions(undefined)).toEqual(DEFAULT_HUD);
    expect(parseHudActions(['run', 'run', 'x', 'food:egg', 'craving', 'water500', 'weight'])).toEqual(['run', 'food:egg', 'craving', 'water500']);
    expect(parseHudActions([])).toEqual([]);
  });
  it('alternar respeta el tope y el orden de elección', () => {
    expect(toggleHudAction(['run'], 'water250')).toEqual(['run', 'water250']);
    expect(toggleHudAction(['run', 'water250'], 'run')).toEqual(['water250']);
    expect(toggleHudAction(['run', 'water250', 'weight', 'craving'], 'water500')).toEqual(['run', 'water250', 'weight', 'craving']);
  });
});
