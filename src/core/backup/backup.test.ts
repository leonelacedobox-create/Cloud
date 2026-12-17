import { describe, expect, it } from 'vitest';
import { memoryStorage } from '@/test/memoryStorage';
import { backupFilename, backupSum, buildBackup, canonical, checkSum, fingerprint, hash64, sectionCount } from './backup';

const KEYS = { boot: 'dos:boot', profile: 'dos:profile', weights: 'dos:weights', runs: 'dos:runs', activeRun: 'dos:activeRun', days: 'dos:days' };

describe('respaldo', () => {
  it('incluye las claves persistidas, excluye efímeras y corruptas', () => {
    const s = memoryStorage({
      'dos:boot': '{"v":1,"data":{"count":3}}',
      'dos:profile': '{"v":2,"data":{"startWeight":90}}',
      'dos:weights': '{"v":1,"data":[{"date":"2026-12-01","kg":90,"ts":1},{"date":"2026-12-02","kg":89.8,"ts":2}]}',
      'dos:runs': 'NO-JSON',
      'dos:activeRun': '{"v":1,"data":{}}',
    });
    const b = buildBackup(s, KEYS, { app: 'X', version: '0.0.50', now: new Date('2026-12-17T10:00:00Z') });
    expect(b.format).toBe('deficit-os-backup');
    expect(b.exportedAt).toBe('2026-12-17T10:00:00.000Z');
    expect(Object.keys(b.keys).sort()).toEqual(['profile', 'weights']);
    expect(b.items).toEqual({ weights: 2 }); // el perfil es configuración: no se cuenta
    // ida y vuelta por JSON sin pérdida
    expect(JSON.parse(JSON.stringify(b))).toEqual(b);
  });
  it('nombre de archivo, con hora para que dos exportaciones del mismo día no se pisen', () => {
    expect(backupFilename('2026-12-17')).toBe('deficit-os-respaldo-2026-12-17.json');
    expect(backupFilename('2026-12-17', '0905')).toBe('deficit-os-respaldo-2026-12-17-0905.json');
    expect(backupFilename('2026-12-17', '21:40')).toBe('deficit-os-respaldo-2026-12-17-2140.json');
  });
  it('clave ilegible en disco: sale de memoria si hay; si no, se omite', () => {
    const s = memoryStorage({ 'dos:profile': '{"v":2,"data":{"startWeight":90}}', 'dos:runs': '{"v":1,"data":[{"id"', 'dos:days': 'X' });
    const mem = (n: string) => (n === 'runs' ? '{"v":1,"data":[{"id":"r1"}]}' : null);
    const b = buildBackup(s, KEYS, { app: 'X', version: '0.0.81', now: new Date(0), fallback: mem });
    expect(b.keys.runs).toEqual({ v: 1, data: [{ id: 'r1' }] });
    expect('days' in b.keys).toBe(false);
    expect(b.items).toEqual({ runs: 1 });
  });
});

describe('huella e integridad (C2 0.0.81)', () => {
  it('JSON canónico: mismo contenido, mismo texto, sin importar el orden de las claves', () => {
    expect(canonical({ b: 1, a: [{ y: 2, x: 'z' }, null], c: undefined })).toBe('{"a":[{"x":"z","y":2},null],"b":1}');
    expect(canonical({ a: 1, b: { d: 1, c: 2 } })).toBe(canonical(JSON.parse('{"b":{"c":2,"d":1},"a":1}')));
    expect(canonical([undefined, 'ñ'])).toBe('[null,"ñ"]');
  });
  it('hash de 64 bits estable y sensible a un solo carácter', () => {
    expect(hash64('deficit')).toMatch(/^[0-9a-f]{16}$/);
    expect(hash64('deficit')).toBe(hash64('deficit'));
    expect(hash64('deficit')).not.toBe(hash64('deficiT'));
    expect(hash64('')).not.toBe(hash64(' '));
  });
  it('la huella viaja con el respaldo y detecta cambios, cortes y reordenamientos inocuos', () => {
    const s = memoryStorage({
      'dos:profile': '{"v":2,"data":{"startWeight":90}}',
      'dos:weights': '{"v":1,"data":[{"date":"2026-12-01","kg":90,"ts":1}]}',
    });
    const b = buildBackup(s, KEYS, { app: 'X', version: '0.0.81', now: new Date(0) });
    expect(b.sum).toBe(backupSum(b.keys));
    const back = JSON.parse(JSON.stringify(b, null, 2));
    expect(checkSum(back)).toBe('ok');
    // reordenado por otra herramienta: sigue igual
    const re = { ...back, keys: { weights: back.keys.weights, profile: back.keys.profile } };
    expect(checkSum(re)).toBe('ok');
    // un pesaje tocado a mano
    back.keys.weights.data[0].kg = 80;
    expect(checkSum(back)).toBe('mismatch');
    // respaldo viejo, sin huella
    expect(checkSum({ keys: b.keys })).toBe('absent');
    expect(checkSum({ keys: b.keys, sum: 'md5:xx' })).toBe('absent');
  });
  it('huella corta para mostrar', () => {
    expect(fingerprint('c64:a1b2c3d4e5f60718')).toBe('A1B2-C3D4');
    expect(fingerprint(undefined)).toBeNull();
    expect(fingerprint('c64:12')).toBeNull();
  });
  it('conteo por sección: listas, días y casos especiales', () => {
    expect(sectionCount('runs', { v: 1, data: [1, 2, 3] })).toBe(3);
    expect(sectionCount('days', { v: 1, data: { '2026-12-01': {}, '2026-12-02': {} } })).toBe(2);
    expect(sectionCount('photos', { v: 1, data: { avatar: 'data:image/png', day1: null, current: null, banner: 'data:image/jpeg' } })).toBe(2);
    expect(sectionCount('cravings', { v: 1, data: { active: null, log: [{}, {}] } })).toBe(2);
    expect(sectionCount('phrases', { v: 1, data: { mine: { behind: ['a', 'b'], goal: ['c'] }, off: ['x'] } })).toBe(3);
    expect(sectionCount('events', { v: 1, data: { snap: null, inbox: [{}] } })).toBe(1);
    expect(sectionCount('profile', { v: 2, data: { startWeight: 90 } })).toBeNull();
    expect(sectionCount('settings', { v: 1, data: {} })).toBeNull();
    expect(sectionCount('runs', 'roto')).toBe(0);
  });
});

describe('semanas sin respaldo', async () => {
  const { backupDebtWeeks } = await import('./backup');
  it('cuenta desde el último respaldo, o desde el inicio si nunca hubo', () => {
    expect(backupDebtWeeks('2026-12-15', '2026-11-01', '2026-12-17')).toBe(0);
    expect(backupDebtWeeks('2026-12-10', '2026-11-01', '2026-12-17')).toBe(1);
    expect(backupDebtWeeks('2026-12-03', '2026-11-01', '2026-12-17')).toBe(2);
    expect(backupDebtWeeks(null, '2026-12-14', '2026-12-17')).toBe(0);
    expect(backupDebtWeeks(null, '2026-12-01', '2026-12-17')).toBe(2);
    expect(backupDebtWeeks('2026-12-20', '2026-11-01', '2026-12-17')).toBe(0); // reloj atrasado
  });
});
