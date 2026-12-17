import { describe, expect, it } from 'vitest';
import { autoDay, autoKey, autoPlan, sosKey, sosRemove } from './auto';

describe('copias automáticas', () => {
  it('una por día y rota las viejas', () => {
    expect(autoPlan([], '2026-12-17')).toEqual({ write: 'auto:2026-12-17', remove: [] });
    expect(autoPlan(['auto:2026-12-15', 'auto:2026-12-16', 'pre-import'], '2026-12-17')).toEqual({ write: 'auto:2026-12-17', remove: [] });
    expect(autoPlan(['auto:2026-12-14', 'auto:2026-12-15', 'auto:2026-12-16'], '2026-12-17')).toEqual({ write: 'auto:2026-12-17', remove: ['auto:2026-12-14'] });
    expect(autoPlan(['auto:2026-12-01', 'auto:2026-12-02', 'auto:2026-12-03', 'auto:2026-12-04'], '2026-12-17').remove).toEqual(['auto:2026-12-01', 'auto:2026-12-02']);
  });
  it('si ya hay de hoy no escribe; con el reloj atrasado tampoco', () => {
    expect(autoPlan(['auto:2026-12-17'], '2026-12-17')).toEqual({ write: null, remove: [] });
    expect(autoPlan(['auto:2026-12-18', 'auto:2026-12-19', 'auto:2026-12-20'], '2026-12-17')).toEqual({ write: null, remove: [] });
  });
  it('clave ↔ día', () => {
    expect(autoDay(autoKey('2026-12-17'))).toBe('2026-12-17');
  });
  it('emergencia: una por sesión, quedan las 3 últimas, no tocan las diarias', () => {
    const k = ['2026-12-17T10:00:00.000Z', '2026-12-17T09:00:00.000Z', '2026-12-16T22:00:00.000Z', '2026-12-17T11:00:00.000Z'].map(sosKey);
    expect(sosRemove([...k, 'auto:2026-12-01', 'pre-import'])).toEqual([sosKey('2026-12-16T22:00:00.000Z')]);
    expect(sosRemove(k.slice(0, 3))).toEqual([]);
    expect(autoPlan([...k, 'auto:2026-12-16'], '2026-12-17')).toEqual({ write: 'auto:2026-12-17', remove: [] });
  });
});
