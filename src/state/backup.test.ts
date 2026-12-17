import { describe, expect, it } from 'vitest';
import { STORAGE_KEYS } from '@/config/app';
import { BACKUP_EXCLUDE } from '@/core/backup/backup';
import { applyBackup, importTargets } from './backup';

describe('destinos de importación', () => {
  it('cada clave respaldable tiene su store, con la misma clave real', () => {
    const t = importTargets();
    const names = Object.keys(STORAGE_KEYS).filter((k) => !(BACKUP_EXCLUDE as readonly string[]).includes(k));
    expect(t.map((x) => x.name).sort()).toEqual(names.sort());
    for (const x of t) expect(x.key).toBe(STORAGE_KEYS[x.name as keyof typeof STORAGE_KEYS]);
  });
  it('sin almacenamiento no recarga ni promete nada', async () => {
    let reloaded = false;
    const plan = { entries: [], ok: true, blockers: [], warnings: [], counts: { weights: 0, runs: 0, days: 0, strength: 0, photos: 0 } };
    const r = await applyBackup({ format: 'deficit-os-backup', schema: 1, app: '', version: '', exportedAt: '', keys: {} }, plan, () => (reloaded = true));
    expect(r).toEqual({ ok: false, error: 'Almacenamiento no disponible.' });
    expect(reloaded).toBe(false);
  });
});
