import { describe, expect, it } from 'vitest';
import { swLabel, updateAllowed } from './update';

describe('actualización', () => {
  it('etiqueta sin hash', () => {
    expect(swLabel('0.0.58-1a2b3c4d')).toBe('0.0.58');
    expect(swLabel(null)).toBeNull();
    expect(swLabel('')).toBeNull();
  });
  it('nunca durante una carrera', () => {
    expect(updateAllowed('idle')).toBe(true);
    expect(updateAllowed('finished')).toBe(true);
    expect(updateAllowed('running')).toBe(false);
    expect(updateAllowed('paused')).toBe(false);
  });
});
