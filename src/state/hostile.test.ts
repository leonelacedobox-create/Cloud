import { describe, expect, it } from 'vitest';
import { planImport } from '@/core/backup/restore';
import { goalDistance } from '@/core/mission/distance';
import { milestones } from '@/core/mission/milestones';
import { importTargets } from './backup';

/** Un respaldo es un archivo cualquiera: puede venir editado, roto o armado a propósito. */
const targets = () => importTargets();
const check = (name: string, data: unknown, v = name === 'profile' ? 2 : 1) => targets().find((t) => t.name === name)!.validate({ v, data });
const good = { startWeight: 98, targetWeight: 86, startDate: '2026-11-01T08:00:00.000Z', deadline: '2027-03-01', createdAt: '2026-11-01T08:00:00.000Z' };

describe('respaldo hostil', () => {
  it('un perfil con valores imposibles no se importa (colgaba la app al abrir)', () => {
    expect(check('profile', good).status).toBe('ok');
    for (const bad of [{ startWeight: 1e9 }, { targetWeight: -3 }, { startDate: 'nope' }, { deadline: '2026-99-99' }, { deadline: '2027-02-30' }]) {
      expect(check('profile', { ...good, ...bad }).status).toBe('invalid');
    }
    const plan = planImport({ format: 'deficit-os-backup', schema: 1, app: '', version: '', exportedAt: '', keys: { profile: { v: 2, data: { ...good, startWeight: 1e9 } } } }, targets());
    expect(plan.ok).toBe(false);
    expect(plan.blockers[0]).toMatch(/perfil válido/);
  });

  it('claves __proto__ y constructor no contaminan nada', () => {
    const r = check('days', JSON.parse('{"__proto__":{"polluted":1},"constructor":{"x":1},"2026-01-01":{"waterMl":500,"food":[]}}'));
    expect(r.status).toBe('ok');
    expect(Object.keys((r as { value: object }).value)).toEqual(['2026-01-01']);
    expect(({} as Record<string, unknown>).polluted).toBeUndefined();
  });

  it('los hitos y la distancia a la meta tienen tope aunque los pesos sean absurdos', () => {
    const t0 = Date.now();
    expect(milestones([], 1e9, 86, '2026-01-01', 2).length).toBeLessThanOrEqual(250);
    const d = goalDistance({ startKg: 1e9, targetKg: 86, currentKg: 1e9, today: '2026-12-17', deadline: '2027-03-01', weekAgoKg: null, lastWeighDay: null, step: 2 } as Parameters<typeof goalDistance>[0]);
    expect(d.ticks.length).toBeLessThanOrEqual(250);
    expect(Date.now() - t0).toBeLessThan(200);
  });
});
