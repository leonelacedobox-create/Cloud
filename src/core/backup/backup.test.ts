import { describe, expect, it } from 'vitest';
import { memoryStorage } from '@/test/memoryStorage';
import { backupFilename, backupSummary, buildBackup } from './backup';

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
    expect(backupSummary(b)).toEqual({ keys: 2, weights: 2, runs: 0, days: 0, strength: 0 });
    // ida y vuelta por JSON sin pérdida
    expect(JSON.parse(JSON.stringify(b))).toEqual(b);
  });
  it('nombre de archivo', () => {
    expect(backupFilename('2026-12-17')).toBe('deficit-os-respaldo-2026-12-17.json');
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
