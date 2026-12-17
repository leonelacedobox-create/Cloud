import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { STORAGE_KEYS, STORAGE_PREFIX } from '@/config/app';
import { BACKUP_FORMAT } from '@/core/backup/backup';
import { HUD_MODULES } from '@/core/hud/layout';
import { TILE_IDS } from '@/core/hud/tiles';

/**
 * Congelamiento hacia 1.0 (C2 v0.0.96): lo que ya está guardado en los teléfonos no puede cambiar de forma callada.
 * Si esta prueba falla, el cambio rompe datos o respaldos existentes: subí la versión del almacén, escribí la
 * migración en su `parse` y recién ahí actualizá la lista de acá. Ver docs/FREEZE-1.0.md.
 */

/** Almacenes persistidos y su versión de formato. */
const FROZEN_STORES: Record<string, number> = {
  activeRoutine: 1,
  caffeine: 1,
  campaign: 1,
  cravings: 1,
  days: 1,
  evac: 1,
  events: 1,
  foods: 1,
  gallery: 1,
  ledger: 1,
  measures: 1,
  pains: 1,
  photos: 1,
  phrases: 1,
  plan: 1,
  profile: 2,
  runs: 1,
  settings: 1,
  strength: 1,
  ui: 1,
  weights: 1,
  workouts: 1,
};

/** Claves de localStorage (todas con el prefijo «dos:»). */
const FROZEN_KEYS = [
  'activeRoutine', 'activeRun', 'boot', 'caffeine', 'campaign', 'cravings', 'days', 'evac', 'events', 'foods', 'gallery', 'ledger',
  'measures', 'pains', 'photos', 'phrases', 'plan', 'profile', 'runs', 'settings', 'sim', 'strength', 'ui', 'weights', 'workouts',
];

/** Claves de la bóveda (IndexedDB «dos-vault»): copias, simulación y carreras rescatadas. */
const FROZEN_VAULT: [file: string, name: string, value: string][] = [
  ['src/state/run.ts', 'VAULT_ACTIVE', 'run:active'],
  ['src/state/run.ts', 'VAULT_UNSAVED', 'run:unsaved:'],
  ['src/state/backup.ts', 'PRE_IMPORT', 'pre-import'],
  ['src/state/sim.ts', 'SIM_REAL', 'sim:real'],
  ['src/core/backup/auto.ts', 'AUTO_PREFIX', 'auto:'],
  ['src/core/backup/auto.ts', 'SOS_PREFIX', 'sos:'],
];

const FROZEN_MODULES = [
  'deviation', 'weighin', 'report', 'plan', 'intensity', 'predictor', 'distance', 'projection', 'scenario', 'budget', 'hydration',
  'sleep', 'sleepperf', 'caffeine', 'steps', 'strength', 'training', 'reto100', 'load', 'pain', 'fitness', 'checklist', 'streak',
  'dindex', 'clean', 'challenges', 'patches', 'monthkm', 'heatmap', 'debt', 'trend', 'weekcmp', 'whtr', 'chart', 'operator',
];

const FROZEN_TILES = ['kcal', 'deviation', 'weight', 'left', 'streak', 'kmWeek', 'water', 'steps', 'sleep', 'load', 'caffeine', 'daysLeft', 'pain', 'fitness'];

const sources = (dir: string): string[] =>
  readdirSync(dir).flatMap((f) => {
    const p = join(dir, f);
    if (statSync(p).isDirectory()) return sources(p);
    return /\.tsx?$/.test(f) && !/\.test\.tsx?$/.test(f) ? [p] : [];
  });

describe('congelamiento 1.0: formato de los datos guardados', () => {
  it('cada almacén persistido conserva su clave y su versión', () => {
    const found: Record<string, number> = {};
    for (const f of sources('src')) {
      const s = readFileSync(f, 'utf8');
      for (const m of s.matchAll(/createPersistedStore(?:<[^(]*?>)?\(\{\s*key: ([^,]+),\s*version: (\d+)/g)) {
        const key = /^STORAGE_KEYS\.(\w+)$/.exec(m[1]!.trim());
        expect(key, `${f}: la clave tiene que salir de STORAGE_KEYS`).not.toBeNull();
        found[key![1]!] = Number(m[2]);
      }
    }
    expect(found).toEqual(FROZEN_STORES);
  });

  it('las claves de localStorage no cambian', () => {
    expect(STORAGE_PREFIX).toBe('dos:');
    expect(Object.keys(STORAGE_KEYS).sort()).toEqual([...FROZEN_KEYS].sort());
    for (const [k, v] of Object.entries(STORAGE_KEYS)) expect(v).toBe(`dos:${k}`);
  });

  it('las claves de la bóveda no cambian', () => {
    for (const [file, name, value] of FROZEN_VAULT) expect(readFileSync(file, 'utf8')).toContain(`const ${name} = '${value}';`);
  });

  it('el formato del respaldo no cambia de nombre', () => expect(BACKUP_FORMAT).toBe('deficit-os-backup'));

  it('los módulos y casillas del HUD guardados en el orden del usuario siguen existiendo', () => {
    expect(HUD_MODULES.map((m) => m.id)).toEqual(FROZEN_MODULES);
    expect([...TILE_IDS]).toEqual(FROZEN_TILES);
  });
});
