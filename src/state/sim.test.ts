import { describe, expect, it } from 'vitest';
import { sectionCount } from '@/core/backup/backup';
import { planImport } from '@/core/backup/restore';
import { localMs } from '@/core/sim/generate';
import { importTargets } from './backup';
import { enterSim, exitSim, simBackup } from './sim';

describe('modo simulación (C2 0.0.85)', () => {
  it('cada sección generada pasa la validación real de su store sin perder registros', () => {
    const b = simBackup('2026-12-17', localMs('2026-12-17', 15), 7);
    const plan = planImport(b, importTargets());
    expect(plan.blockers).toEqual([]);
    expect(plan.ok).toBe(true);
    for (const e of plan.entries) {
      if (!(e.name in b.keys)) continue;
      expect(e.status, e.name).toBe('ok');
      const raw = sectionCount(e.name, b.keys[e.name]);
      if (raw !== null) expect(sectionCount(e.name, { v: 1, data: e.value }), e.name).toBe(raw);
    }
    expect(plan.counts.runs).toBeGreaterThan(12);
    // entra por el HUD; ajustes, frases, atajos y campaña siguen siendo los del operador
    expect((b.keys.ui as { data: { tab: string } }).data.tab).toBe('hud');
    expect(Object.keys(b.keys)).toEqual(expect.arrayContaining(['settings', 'phrases', 'foods', 'campaign']));
  });
  it('sin almacenamiento (ni bóveda) no entra ni sale', async () => {
    let reloaded = false;
    expect(await enterSim({ reload: () => (reloaded = true) })).toEqual({ ok: false, error: 'Almacenamiento no disponible.' });
    expect(await exitSim({ reload: () => (reloaded = true) })).toEqual({ ok: false, error: 'No estás en modo simulación.' });
    expect(reloaded).toBe(false);
  });
});
