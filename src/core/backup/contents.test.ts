import { describe, expect, it } from 'vitest';
import { memoryStorage } from '@/test/memoryStorage';
import { buildBackup } from './backup';
import { backupContents, integrityOf, itemsMismatch } from './contents';
import { parseBackup } from './restore';

const KEYS = { profile: 'dos:profile', weights: 'dos:weights', runs: 'dos:runs', settings: 'dos:settings', pains: 'dos:pains', zz: 'dos:zz' };
const disk = () =>
  memoryStorage({
    'dos:zz': '{"v":1,"data":[1]}',
    'dos:pains': '{"v":1,"data":[]}',
    'dos:runs': '{"v":1,"data":[{"id":"a"},{"id":"b"}]}',
    'dos:settings': '{"v":1,"data":{"sound":true}}',
    'dos:profile': '{"v":2,"data":{"startWeight":90}}',
  });

describe('contenido del respaldo (C2 0.0.81)', () => {
  it('sección por sección, en el orden de siempre, desconocidas al final', () => {
    const b = buildBackup(disk(), KEYS, { app: '', version: '', now: new Date(0) });
    expect(backupContents(b)).toEqual([
      { name: 'profile', label: 'Perfil', n: null },
      { name: 'runs', label: 'Carreras', n: 2 },
      { name: 'settings', label: 'Ajustes', n: null },
      { name: 'pains', label: 'Dolores', n: 0 },
      { name: 'zz', label: 'zz', n: 1 },
    ]);
  });
  it('detecta una sección cortada, agregada o quitada; sin conteos anotados no compara', () => {
    const b = buildBackup(disk(), KEYS, { app: '', version: '', now: new Date(0) });
    expect(itemsMismatch(b)).toEqual([]);
    const cut = { ...b, keys: { ...b.keys, runs: { v: 1, data: [{ id: 'a' }] } } };
    expect(itemsMismatch(cut)).toEqual(['Carreras']);
    const { runs: _gone, ...rest } = b.keys;
    expect(itemsMismatch({ ...b, keys: rest })).toEqual(['Carreras']);
    expect(itemsMismatch({ ...b, keys: { ...b.keys, weights: { v: 1, data: [{}] } } })).toEqual(['Pesajes']);
    expect(itemsMismatch({ keys: cut.keys })).toEqual([]);
  });
  it('la lectura del archivo conserva huella y conteos (y descarta conteos basura)', () => {
    const b = buildBackup(disk(), KEYS, { app: '', version: '', now: new Date(0) });
    const r = parseBackup(JSON.stringify({ ...b, items: { ...b.items, raro: -1, otro: 'x', medio: 1.5 } }));
    if (!r.ok) throw new Error(r.error);
    expect(r.backup.sum).toBe(b.sum);
    expect(r.backup.items).toEqual(b.items);
    expect(integrityOf(r.backup)).toEqual({ sum: 'ok', short: [] });
    const t = parseBackup(JSON.stringify(b).replace('"id":"b"', '"id":"B"'));
    if (!t.ok) throw new Error(t.error);
    expect(integrityOf(t.backup)).toEqual({ sum: 'mismatch', short: [] });
  });
});
