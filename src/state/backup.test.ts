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
    const plan = { entries: [], ok: true, blockers: [], warnings: [], counts: { weights: 0, runs: 0, days: 0, strength: 0, workouts: 0, photos: 0, measures: 0, cravings: 0, caffeine: 0, pains: 0 }, integrity: { sum: 'absent' as const, short: [] } };
    const r = await applyBackup({ format: 'deficit-os-backup', schema: 1, app: '', version: '', exportedAt: '', keys: {} }, plan, { reload: () => (reloaded = true) });
    expect(r).toEqual({ ok: false, error: 'Almacenamiento no disponible.' });
    expect(reloaded).toBe(false);
  });
});

describe('combinar sobre la misión del teléfono', async () => {
  const { mergedBackup, canMerge } = await import('./backup');
  const { parseBackup, planImport } = await import('@/core/backup/restore');
  const { profileStore } = await import('./profile');
  const { weightsStore } = await import('./weights');
  const { runsStore } = await import('./runs');
  it('une historial y deja el perfil del teléfono', () => {
    const mine = { startWeight: 95, targetWeight: 85, startDate: '2026-11-01T00:00:00.000Z', deadline: '2027-03-01', createdAt: '2026-11-01T00:00:00.000Z' };
    profileStore.set(mine);
    weightsStore.set([{ date: '2026-12-10', kg: 92, ts: 10 }, { date: '2026-12-11', kg: 91.8, ts: 11 }]);
    runsStore.set([]);
    expect(canMerge()).toBe(true);
    const other = { ...mine, targetWeight: 80 };
    const r = parseBackup(
      JSON.stringify({
        format: 'deficit-os-backup', schema: 1, app: '', version: '0.0.72', exportedAt: '',
        keys: {
          profile: { v: 2, data: other },
          weights: { v: 1, data: [{ date: '2026-12-01', kg: 94, ts: 1 }, { date: '2026-12-10', kg: 93, ts: 5 }] },
        },
      }),
    );
    if (!r.ok) throw new Error(r.error);
    const m = mergedBackup(r.backup, planImport(r.backup, importTargets()));
    expect(m.plan.ok).toBe(true);
    expect(m.plan.counts.weights).toBe(3); // 01, 10 (el del teléfono, más nuevo), 11
    const w = m.plan.entries.find((e) => e.name === 'weights')!.value as { date: string; kg: number }[];
    expect(w.find((e) => e.date === '2026-12-10')!.kg).toBe(92);
    expect(m.plan.entries.find((e) => e.name === 'profile')!.value).toEqual(mine);
    // todo lo combinado sale con la versión de esquema actual de cada store
    expect((m.backup.keys.profile as { v: number }).v).toBe(profileStore.version);
  });
  it('sesiones de entrenamiento: unión por id, ordenadas, y cuentan en la vista previa (C2 0.0.50)', async () => {
    const { workoutsStore } = await import('./workouts');
    const w = (id: string, ts: number) => ({ id, date: '2026-12-10', ts, kind: 'hiit', label: 'Tabata', totalS: 280, workS: 160, kcal: 40 });
    workoutsStore.set([w('a', 2) as never, w('b', 5) as never]);
    const r = parseBackup(
      JSON.stringify({
        format: 'deficit-os-backup', schema: 1, app: '', version: '0.0.49', campaign: 2, exportedAt: '',
        keys: { profile: { v: 2, data: profileStore.get() }, workouts: { v: 1, data: [w('c', 1), w('a', 2), { id: 'roto' }] } },
      }),
    );
    if (!r.ok) throw new Error(r.error);
    const m = mergedBackup(r.backup, planImport(r.backup, importTargets()));
    expect(m.plan.ok).toBe(true);
    const ws = m.plan.entries.find((e) => e.name === 'workouts')!.value as { id: string }[];
    expect(ws.map((x) => x.id)).toEqual(['c', 'a', 'b']);
    expect(m.plan.counts.workouts).toBe(3);
  });
});

describe('respaldo con el almacenamiento lleno', async () => {
  const { backupSource } = await import('./backup');
  const { createPersistedStore } = await import('@/core/storage/persisted');
  const { buildBackup } = await import('@/core/backup/backup');
  it('los stores que no pudieron escribir salen de memoria; el resto, de disco', () => {
    const disk = new Map<string, string>([['k:a', JSON.stringify({ v: 1, data: [1] })], ['k:b', JSON.stringify({ v: 1, data: 'viejo' })]]);
    let full = false;
    const storage = {
      getItem: (k: string) => disk.get(k) ?? null,
      setItem: (k: string, v: string) => {
        if (full) throw new DOMException('lleno', 'QuotaExceededError');
        disk.set(k, v);
      },
      removeItem: (k: string) => void disk.delete(k),
    };
    const parse = (d: unknown) => d as never;
    const a = createPersistedStore<number[]>({ key: 'k:a', version: 1, initial: [], parse, storage });
    const b = createPersistedStore<string>({ key: 'k:b', version: 1, initial: '', parse, storage });
    expect(backupSource(storage, [a, b])).toBe(storage); // sin fallas: disco tal cual
    full = true;
    a.set([1, 2, 3]); // no entra
    expect(a.lastError()).not.toBeNull();
    expect(disk.get('k:a')).toBe(JSON.stringify({ v: 1, data: [1] }));
    const src = backupSource(storage, [a, b]);
    const bk = buildBackup(src, { a: 'k:a', b: 'k:b' }, { app: '', version: '', now: new Date(0) });
    expect(bk.keys).toEqual({ a: { v: 1, data: [1, 2, 3] }, b: { v: 1, data: 'viejo' } });
  });
});

describe('autoverificación al exportar (C2 0.0.81)', async () => {
  const { verifyExport } = await import('./backup');
  const { buildBackup } = await import('@/core/backup/backup');
  const { memoryStorage } = await import('@/test/memoryStorage');
  const profile = { startWeight: 95, targetWeight: 85, startDate: '2026-11-01T00:00:00.000Z', deadline: '2027-03-01', createdAt: '2026-11-01T00:00:00.000Z' };
  const fresh = () =>
    buildBackup(
      memoryStorage({
        'dos:profile': JSON.stringify({ v: 2, data: profile }),
        'dos:weights': JSON.stringify({ v: 1, data: [{ date: '2026-12-01', kg: 94, ts: 1 }] }),
      }),
      STORAGE_KEYS,
      { app: 'DEFICIT//OS', version: '0.0.81', campaign: 2, now: new Date('2026-12-17T12:00:00Z') },
    );
  it('un respaldo recién armado se podría importar tal cual', () => {
    expect(verifyExport(JSON.stringify(fresh()))).toEqual({ ok: true });
  });
  it('avisa si el archivo no se podría restaurar o no cierra la huella', () => {
    const b = fresh();
    const noProfile = { ...b, keys: { weights: b.keys.weights } };
    const r = verifyExport(JSON.stringify(noProfile));
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.problems[0]).toMatch(/perfil válido/);
      expect(r.problems).toContain('La huella no coincide con el contenido.');
    }
    expect(verifyExport('{"format":"otra"}')).toEqual({ ok: false, problems: ['No es un respaldo de DEFICIT//OS.'] });
  });
});

describe('borrar todos los datos', async () => {
  const { wipeAll } = await import('./backup');
  const { runStore } = await import('./run');
  const { initialRun } = await import('@/core/run/engine');
  it('nunca durante una carrera', async () => {
    runStore.set({ ...initialRun(), status: 'running' });
    let reloaded = false;
    expect(await wipeAll({ reload: () => (reloaded = true) })).toBe(false);
    expect(reloaded).toBe(false);
    runStore.set(initialRun());
  });
  it('borra toda clave de la app (no sólo los almacenes) menos el registro de arranque, y recarga', async () => {
    class Fake {
      removeItem(k: string) {
        delete (this as unknown as Record<string, string>)[k];
      }
    }
    const ls = Object.assign(new Fake(), { 'dos:boot': '{}', 'dos:activeRun': '{}', 'dos:sim': '{}', 'dos:runs': '{}', 'otra-app': 'x' });
    (globalThis as { localStorage?: unknown }).localStorage = ls;
    let reloaded = false;
    expect(await wipeAll({ reload: () => (reloaded = true) })).toBe(true);
    expect(Object.keys(ls).sort()).toEqual(['dos:boot', 'otra-app']);
    expect(reloaded).toBe(true);
    delete (globalThis as { localStorage?: unknown }).localStorage;
  });
});

describe('add-on evacuación en el respaldo (C2 0.0.100)', async () => {
  const { planImport } = await import('@/core/backup/restore');
  const { mergedBackup } = await import('./backup');
  const { evacStore } = await import('@/modules/evacuation/storageAdapter');
  const { DEFAULT_EVAC } = await import('@/modules/evacuation/config');
  const profile = { v: 2, data: { startWeight: 95, targetWeight: 85, startDate: '2026-11-01T00:00:00.000Z', deadline: '2027-03-01', createdAt: '2026-11-01T00:00:00.000Z' } };
  const base = { format: 'deficit-os-backup' as const, schema: 1, app: '', version: '0.0.99', exportedAt: '' };
  it('un respaldo de antes del add-on (sin «evac») se importa igual: la clave queda en sus valores por defecto', () => {
    const plan = planImport({ ...base, keys: { profile } }, importTargets());
    expect(plan.ok).toBe(true);
    expect(plan.entries.find((e) => e.name === 'evac')?.status).toBe('missing');
    expect(plan.warnings.join(' ')).not.toMatch(/desconocidas/);
  });
  it('un respaldo con «evac» la trae reparada; combinar deja la configuración del teléfono y une los resultados', () => {
    const plan = planImport({ ...base, keys: { profile, evac: { v: 1, data: { config: { hordeSpeedKmh: 11, noRadarMode: true } } } } }, importTargets());
    const e = plan.entries.find((x) => x.name === 'evac');
    expect(e?.status).toBe('ok');
    expect(e?.value).toEqual({ config: { ...DEFAULT_EVAC, hordeSpeedKmh: 11, noRadarMode: true }, live: null, log: [] });
    const res = (at: number, outcome: string, debtKm = 0) => ({ at, day: '2026-12-10', runId: `r${at}`, outcome, km: 2, goalKm: 3, hordeKmh: 8, leadM: 300, gapM: 0, fleeMs: 900_000, debtKm });
    evacStore.set({ config: DEFAULT_EVAC, live: null, log: [res(1, 'EXTRACTED'), res(2, 'CAUGHT', 1)] as never });
    const inc = { config: { hordeSpeedKmh: 11 }, log: [res(2, 'CAUGHT', 1), res(3, 'CAUGHT', 2)] };
    const plan2 = planImport({ ...base, keys: { profile, evac: { v: 1, data: inc } } }, importTargets());
    const m = mergedBackup({ ...base, keys: { profile, evac: { v: 1, data: inc } } }, plan2);
    const data = (m.backup.keys.evac as { data: { config: unknown; log: { at: number }[] } }).data;
    expect(data.config).toEqual(DEFAULT_EVAC);
    expect(data.log.map((r) => r.at)).toEqual([1, 2, 3]);
  });
});
