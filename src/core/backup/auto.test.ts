import { describe, expect, it } from 'vitest';
import { autoDay, autoKey, autoPlan, autoRetain, isWeekly, sosKey, sosRemove } from './auto';
import { addDays } from '@/core/time/dates';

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
  it('además de los últimos 3 días, la última copia de cada semana durante 4 semanas (C2 0.0.83)', () => {
    // 40 días seguidos abriendo la app, hasta el jueves 17/12/2026
    const days = Array.from({ length: 40 }, (_, i) => addDays('2026-12-17', -i));
    const kept = [...autoRetain(days, '2026-12-17')].sort();
    // 15, 16, 17 + domingos de las semanas que caen en los últimos 28 días (22/11 está a 25; 15/11, a 32)
    expect(kept).toEqual(['2026-11-22', '2026-11-29', '2026-12-06', '2026-12-13', '2026-12-15', '2026-12-16', '2026-12-17']);
    const keys = days.map(autoKey);
    const plan = autoPlan(keys, '2026-12-17');
    expect(plan.write).toBeNull();
    expect(plan.remove).toHaveLength(33);
    expect(plan.remove).not.toContain('auto:2026-12-13');
    // con huecos: si la semana no tiene domingo, queda su último día con copia
    expect([...autoRetain(['2026-12-02', '2026-12-03', '2026-12-09', '2026-12-16', '2026-12-17'], '2026-12-17')].sort()).toEqual(['2026-12-03', '2026-12-09', '2026-12-16', '2026-12-17']);
    expect(isWeekly('2026-12-13', days)).toBe(true);
    expect(isWeekly('2026-12-16', days)).toBe(false);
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
