import { describe, expect, it } from 'vitest';
import { inactivity, lastActivityTs } from './inactivity';

const H = 3_600_000;
describe('inactividad', () => {
  it('activo, aviso e inactivo', () => {
    expect(inactivity(0, 0, 10 * H)).toMatchObject({ state: 'active', hours: 10, leftH: 38 });
    expect(inactivity(0, 0, 40 * H).state).toBe('idle');
    expect(inactivity(0, 0, 48 * H).state).toBe('idle');
    expect(inactivity(0, 0, 49 * H)).toMatchObject({ state: 'inactive', hours: 49, leftH: 0 });
  });
  it('sin actividad cuenta desde el arranque', () => {
    expect(inactivity(null, 0, 72 * H)).toMatchObject({ state: 'inactive', lastTs: null });
  });
  it('la última entre carreras y fuerza', () => {
    expect(lastActivityTs([{ endedAt: 5 }, { endedAt: 9 }], [{ ts: 7 }])).toBe(9);
    expect(lastActivityTs([], [{ ts: 7 }])).toBe(7);
    expect(lastActivityTs([])).toBeNull();
  });
});
