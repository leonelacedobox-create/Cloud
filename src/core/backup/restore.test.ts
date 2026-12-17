import { describe, expect, it } from 'vitest';
import { createPersistedStore } from '@/core/storage/persisted';
import { memoryStorage } from '@/test/memoryStorage';
import { buildBackup, type Backup } from './backup';
import { applyReplace, compareApp, countsOf, MAX_BACKUP_BYTES, parseBackup, planImport, type StoreTarget } from './restore';

const KEYS = { boot: 'dos:boot', profile: 'dos:profile', weights: 'dos:weights', runs: 'dos:runs', activeRun: 'dos:activeRun' };

const isNum = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
/** Stores de juguete con la misma mecánica que los reales (versión, migración, filtro). */
function targets(storage = memoryStorage()): StoreTarget[] {
  const profile = createPersistedStore<{ kg: number; bio?: string } | null>({
    key: KEYS.profile,
    version: 2,
    initial: null,
    storage,
    parse: (d, from) => {
      const p = d as { kg?: unknown; bio?: unknown } | null;
      if (!p || !isNum(p.kg)) return null;
      return from < 2 ? { kg: p.kg } : { kg: p.kg, bio: String(p.bio ?? '') };
    },
  });
  const list = (key: string) =>
    createPersistedStore<number[]>({ key, version: 1, initial: [], storage, parse: (d) => (Array.isArray(d) ? d.filter(isNum) : null) });
  const s = { profile, weights: list(KEYS.weights), runs: list(KEYS.runs) };
  return Object.entries(s).map(([name, st]) => ({ name, key: st.key, validate: (e: unknown) => st.validate(e) }));
}

const backup = (keys: Record<string, unknown>, extra: Partial<Backup> = {}) =>
  JSON.stringify({ format: 'deficit-os-backup', schema: 1, app: 'DEFICIT//OS', version: '0.0.70', exportedAt: '2026-12-10T10:00:00.000Z', keys, ...extra });

describe('leer el archivo', () => {
  it('rechaza lo que no es un respaldo, con un motivo claro', () => {
    expect(parseBackup('hola')).toEqual({ ok: false, error: 'El archivo no es un JSON válido.' });
    expect(parseBackup('[]')).toMatchObject({ ok: false, error: 'No es un respaldo de DEFICIT//OS.' });
    expect(parseBackup('{"format":"otra-app"}')).toMatchObject({ ok: false });
    expect(parseBackup(backup({}, { schema: 0 }))).toMatchObject({ ok: false, error: 'Respaldo dañado: esquema ilegible.' });
    expect(parseBackup(backup({}, { schema: 9 }))).toMatchObject({ ok: false, error: expect.stringContaining('más nueva') });
    expect(parseBackup(backup({}, { keys: [] as never }))).toMatchObject({ ok: false, error: 'Respaldo dañado: no trae datos.' });
    expect(parseBackup(' '.repeat(MAX_BACKUP_BYTES + 1))).toMatchObject({ ok: false, error: expect.stringContaining('grande') });
  });
  it('acepta el formato que exporta la app (ida y vuelta)', () => {
    const s = memoryStorage({ 'dos:profile': '{"v":2,"data":{"kg":90,"bio":"x"}}', 'dos:weights': '{"v":1,"data":[90,89.5]}' });
    const b = buildBackup(s, KEYS, { app: 'DEFICIT//OS', version: '0.0.70', now: new Date('2026-12-17T10:00:00Z') });
    const r = parseBackup(JSON.stringify(b));
    expect(r.ok && r.backup).toEqual(b);
  });

  it('guarda la campaña que lo exportó; los viejos no la traen (campaña 1) y un valor roto se ignora', () => {
    const s = memoryStorage({ 'dos:profile': '{"v":2,"data":{"kg":90}}' });
    const b = buildBackup(s, KEYS, { app: 'DEFICIT//OS', version: '0.0.1', campaign: 2, now: new Date('2026-12-17T10:00:00Z') });
    expect(b.campaign).toBe(2);
    const r = parseBackup(JSON.stringify(b));
    expect(r.ok && r.backup.campaign).toBe(2);
    const old = parseBackup(backup({ profile: { v: 2, data: { kg: 90 } } }));
    expect(old.ok && 'campaign' in old.backup).toBe(false);
    for (const bad of [0, 1.5, '2', null]) {
      const x = parseBackup(backup({ profile: { v: 2, data: { kg: 90 } } }, { campaign: bad as unknown as number }));
      expect(x.ok && 'campaign' in x.backup).toBe(false);
    }
  });
});

describe('plan de importación', () => {
  it('cuenta lo que se va a cargar ya migrado y filtrado', () => {
    const r = parseBackup(backup({ profile: { v: 1, data: { kg: 95 } }, weights: { v: 1, data: [95, 'x', 94] }, runs: { v: 1, data: [] } }));
    if (!r.ok) throw new Error(r.error);
    const p = planImport(r.backup, targets());
    expect(p.ok).toBe(true);
    expect(p.blockers).toEqual([]);
    expect(p.entries.find((e) => e.name === 'profile')!.value).toEqual({ kg: 95 }); // migrado desde v1
    expect(p.counts.weights).toBe(2); // el valor roto se descarta
  });
  it('bloquea sin perfil, con datos dañados o de una versión futura', () => {
    const t = targets();
    const plan = (keys: Record<string, unknown>) => {
      const r = parseBackup(backup(keys));
      if (!r.ok) throw new Error(r.error);
      return planImport(r.backup, t);
    };
    expect(plan({ weights: { v: 1, data: [] } }).blockers[0]).toContain('perfil');
    expect(plan({ profile: { v: 2, data: { kg: 'no' } } }).blockers[0]).toContain('perfil');
    const bad = plan({ profile: { v: 2, data: { kg: 90 } }, weights: { v: 1, data: 'roto' }, runs: { v: 7, data: [] } });
    expect(bad.ok).toBe(false);
    expect(bad.blockers).toEqual(['Datos de una versión más nueva en: Carreras. Actualizá la app.', 'Datos dañados en: Pesajes.']);
  });
  it('para deshacer, un teléfono vacío (sin perfil) es un destino válido; un perfil roto no', () => {
    const r = parseBackup(backup({}));
    if (!r.ok) throw new Error(r.error);
    expect(planImport(r.backup, targets()).ok).toBe(false);
    expect(planImport(r.backup, targets(), { requireProfile: false }).ok).toBe(true);
    const bad = parseBackup(backup({ profile: { v: 2, data: null } }));
    if (!bad.ok) throw new Error(bad.error);
    expect(planImport(bad.backup, targets(), { requireProfile: false }).ok).toBe(false);
  });
  it('avisa claves desconocidas; ignora las efímeras; las que no vienen quedan vacías', () => {
    const r = parseBackup(backup({ profile: { v: 2, data: { kg: 90 } }, boot: { v: 1, data: {} }, activeRun: {}, futuro: { v: 1, data: 1 } }));
    if (!r.ok) throw new Error(r.error);
    const p = planImport(r.backup, targets());
    expect(p.ok).toBe(true);
    expect(p.warnings).toEqual(['Se ignoran claves desconocidas: futuro.']);
    expect(p.entries.filter((e) => e.status === 'missing').map((e) => e.name)).toEqual(['weights', 'runs']);
  });
});

describe('reemplazo', () => {
  it('escribe el respaldo exacto y borra lo que no trae', () => {
    const storage = memoryStorage({ 'dos:profile': '{"v":2,"data":{"kg":80,"bio":""}}', 'dos:runs': '{"v":1,"data":[5,6]}', otra: 'intacta' });
    const r = parseBackup(backup({ profile: { v: 1, data: { kg: 95 } }, weights: { v: 1, data: [95] } }));
    if (!r.ok) throw new Error(r.error);
    const res = applyReplace(storage, r.backup, planImport(r.backup, targets(storage)));
    expect(res).toEqual({ ok: true, written: 2 });
    expect(storage.data).toEqual({ 'dos:profile': '{"v":1,"data":{"kg":95}}', 'dos:weights': '{"v":1,"data":[95]}', otra: 'intacta' });
    // al recargar, el store migra lo escrito
    const t = targets(storage).find((x) => x.name === 'profile')!;
    expect(t.validate(JSON.parse(storage.data['dos:profile']!))).toEqual({ status: 'ok', value: { kg: 95 } });
  });
  it('si se llena la cuota a mitad, vuelve todo a como estaba', () => {
    const storage = memoryStorage({ 'dos:profile': '{"v":2,"data":{"kg":80,"bio":""}}', 'dos:runs': '{"v":1,"data":[5]}' });
    const before = { ...storage.data };
    const r = parseBackup(backup({ profile: { v: 2, data: { kg: 95, bio: '' } }, weights: { v: 1, data: [1, 2, 3] } }));
    if (!r.ok) throw new Error(r.error);
    const plan = planImport(r.backup, targets(storage));
    const set = storage.setItem;
    let n = 0;
    storage.setItem = (k, v) => {
      if (++n === 2) throw new DOMException('lleno', 'QuotaExceededError');
      set(k, v);
    };
    const res = applyReplace(storage, r.backup, plan);
    expect(res).toEqual({ ok: false, error: 'Sin espacio en el teléfono para importar. No se cambió nada.' });
    expect(storage.data).toEqual(before);
  });
  it('no escribe nada si el plan está bloqueado', () => {
    const storage = memoryStorage({ 'dos:runs': '{"v":1,"data":[5]}' });
    const r = parseBackup(backup({ weights: { v: 1, data: [] } }));
    if (!r.ok) throw new Error(r.error);
    expect(applyReplace(storage, r.backup, planImport(r.backup, targets(storage))).ok).toBe(false);
    expect(storage.data).toEqual({ 'dos:runs': '{"v":1,"data":[5]}' });
  });
});

describe('validación al importar (C2 0.0.82)', () => {
  const disk = () => memoryStorage({ 'dos:profile': '{"v":2,"data":{"kg":90,"bio":""}}', 'dos:weights': '{"v":1,"data":[90,89.5]}', 'dos:runs': '{"v":1,"data":[5]}' });
  const sealed = () => buildBackup(disk(), KEYS, { app: 'DEFICIT//OS', version: '0.0.82', campaign: 2, now: new Date('2026-12-17T12:00:00Z') });
  const read = (b: unknown) => {
    const r = parseBackup(JSON.stringify(b));
    if (!r.ok) throw new Error(r.error);
    return r.backup;
  };
  it('un respaldo sellado e intacto: huella íntegra, sin avisos', () => {
    const p = planImport(read(sealed()), targets(), { app: { version: '0.0.82', campaign: 2 }, now: new Date('2026-12-17T13:00:00Z') });
    expect(p.ok).toBe(true);
    expect(p.integrity).toEqual({ sum: 'ok', short: [] });
    expect(p.warnings).toEqual([]);
  });
  it('editado a mano o cortado: la huella no coincide y se nombra la sección', () => {
    const b = sealed();
    const edited = read({ ...b, keys: { ...b.keys, weights: { v: 1, data: [90, 70] } } });
    expect(planImport(edited, targets()).integrity).toEqual({ sum: 'mismatch', short: [] });
    const cut = read({ ...b, keys: { ...b.keys, runs: { v: 1, data: [] } } });
    expect(planImport(cut, targets()).integrity).toEqual({ sum: 'mismatch', short: ['Carreras'] });
    // la validación de cada sección sigue igual: se puede importar si el usuario lo acepta
    expect(planImport(cut, targets()).ok).toBe(true);
  });
  it('respaldo viejo sin huella: se acepta, marcado como tal', () => {
    const p = planImport(read({ format: 'deficit-os-backup', schema: 1, app: '', version: '0.0.70', exportedAt: '', keys: { profile: { v: 2, data: { kg: 90 } } } }), targets());
    expect(p.integrity).toEqual({ sum: 'absent', short: [] });
  });
  it('avisa si viene de una app más nueva o con fecha en el futuro', () => {
    const b = read({ ...sealed(), version: '0.0.95', exportedAt: '2026-12-25T00:00:00Z' });
    const p = planImport(b, targets(), { app: { version: '0.0.82', campaign: 2 }, now: new Date('2026-12-17T12:00:00Z') });
    expect(p.ok).toBe(true);
    expect(p.warnings).toEqual([expect.stringContaining('C2 · v0.0.95'), expect.stringContaining('futuro')]);
    // un día de desfase entre relojes no alarma
    const near = planImport(read({ ...sealed(), exportedAt: '2026-12-18T10:00:00Z' }), targets(), { now: new Date('2026-12-17T12:00:00Z') });
    expect(near.warnings).toEqual([]);
  });
  it('orden de versiones: campaña primero, después número a número', () => {
    expect(compareApp({ version: '0.0.99', campaign: 1 }, { version: '0.0.1', campaign: 2 })).toBeLessThan(0);
    expect(compareApp({ version: '0.0.10', campaign: 2 }, { version: '0.0.9', campaign: 2 })).toBeGreaterThan(0);
    expect(compareApp({ version: '1.0.0', campaign: 2 }, { version: '0.0.99', campaign: 2 })).toBeGreaterThan(0);
    expect(compareApp({ version: '0.0.82', campaign: 2 }, { version: '0.0.82', campaign: 2 })).toBe(0);
  });
  it('cuenta también lo de C2: medidas, antojos, cafeína y dolores', () => {
    const vals: Record<string, unknown> = { measures: [{}, {}], cravings: { active: null, log: [{}, {}, {}] }, caffeine: [{}], pains: [], photos: { a: 'x', b: null }, gallery: [{}] };
    expect(countsOf((n) => vals[n])).toEqual({ weights: 0, runs: 0, days: 0, strength: 0, workouts: 0, photos: 2, measures: 2, cravings: 3, caffeine: 1, pains: 0 });
  });
});
