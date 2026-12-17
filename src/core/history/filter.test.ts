import { describe, expect, it } from 'vitest';
import type { RunRecord } from '@/core/run/record';
import { activeCount, applyFilter, DEFAULT_FILTER, filterText, fold, parseFilter, totals, type RunFilter } from './filter';

let n = 0;
const run = (date: string, km: number, extra: Partial<RunRecord> = {}): RunRecord => {
  const startedAt = Date.parse(`${date}T10:00:00Z`) + n++;
  const durationMs = km * 330_000;
  return { id: `r${n}`, date, startedAt, endedAt: startedAt + durationMs, durationMs, distanceM: km * 1000, kcal: 0, avgPaceS: km ? 330 : null, maxSpeedMs: 4, splitsMs: [], best1kMs: null, best5kMs: null, route: [], source: 'gps', kg: 90, goal: null, targetPaceS: null, intervals: null, ...extra };
};
const TODAY = '2026-12-17';
const runs = [
  run('2025-11-01', 12, { tags: ['asfalto', 'lluvia'] }),
  run('2026-09-20', 4, { source: 'manual', note: 'Cinta del gimnasio' }),
  run('2026-11-20', 6, { tags: ['tierra'], avgPaceS: 300, note: 'Costanera con viento' }),
  run('2026-12-12', 2.5, { intervals: { workS: 30, restS: 30, rounds: 8 } as never }),
  run('2026-12-15', 1, { test: 'km1', avgPaceS: 250 }),
  run('2026-12-16', 5, { tags: ['asfalto'], avgPaceS: 320 }),
];
const f = (p: Partial<RunFilter>) => ({ ...DEFAULT_FILTER, ...p });
const ids = (l: RunRecord[]) => l.map((r) => r.date);

describe('filtros del historial', () => {
  it('sin filtros: todas, de la más reciente a la más vieja', () => {
    expect(ids(applyFilter(runs, DEFAULT_FILTER, TODAY))).toEqual(['2026-12-16', '2026-12-15', '2026-12-12', '2026-11-20', '2026-09-20', '2025-11-01']);
    expect(activeCount(DEFAULT_FILTER)).toBe(0);
    expect(filterText(DEFAULT_FILTER)).toBe('');
  });

  it('período, distancia y tipo', () => {
    expect(ids(applyFilter(runs, f({ period: '7' }), TODAY))).toEqual(['2026-12-16', '2026-12-15', '2026-12-12']);
    expect(ids(applyFilter(runs, f({ period: '30' }), TODAY))).toEqual(['2026-12-16', '2026-12-15', '2026-12-12', '2026-11-20']);
    expect(ids(applyFilter(runs, f({ period: '365' }), TODAY))).not.toContain('2025-11-01');
    // límites: 5 km cae en 5–10, no en 3–5
    expect(ids(applyFilter(runs, f({ dist: 'mid' }), TODAY))).toEqual(['2026-09-20']);
    expect(ids(applyFilter(runs, f({ dist: 'long' }), TODAY))).toEqual(['2026-12-16', '2026-11-20']);
    expect(ids(applyFilter(runs, f({ dist: 'xl' }), TODAY))).toEqual(['2025-11-01']);
    expect(ids(applyFilter(runs, f({ kind: 'manual' }), TODAY))).toEqual(['2026-09-20']);
    expect(ids(applyFilter(runs, f({ kind: 'intervals' }), TODAY))).toEqual(['2026-12-12']);
    expect(ids(applyFilter(runs, f({ kind: 'test' }), TODAY))).toEqual(['2026-12-15']);
    expect(ids(applyFilter(runs, f({ kind: 'gps' }), TODAY))).toEqual(['2026-12-16', '2026-11-20', '2025-11-01']);
  });

  it('etiquetas: cualquiera dentro del grupo, todas entre grupos', () => {
    expect(ids(applyFilter(runs, f({ tags: ['asfalto', 'tierra'] }), TODAY))).toEqual(['2026-12-16', '2026-11-20', '2025-11-01']);
    expect(ids(applyFilter(runs, f({ tags: ['asfalto', 'lluvia'] }), TODAY))).toEqual(['2025-11-01']);
  });

  it('notas sin tildes ni mayúsculas', () => {
    expect(fold('  Costanera RÁPIDA ')).toBe('costanera rapida');
    expect(ids(applyFilter(runs, f({ q: 'COSTANERA' }), TODAY))).toEqual(['2026-11-20']);
    expect(ids(applyFilter(runs, f({ q: 'gimnasio' }), TODAY))).toEqual(['2026-09-20']);
    expect(applyFilter(runs, f({ q: 'nada' }), TODAY)).toEqual([]);
  });

  it('orden por distancia y por ritmo (sin ritmo al fondo)', () => {
    expect(ids(applyFilter(runs, f({ sort: 'dist' }), TODAY))[0]).toBe('2025-11-01');
    expect(ids(applyFilter(runs, f({ sort: 'old' }), TODAY))[0]).toBe('2025-11-01');
    const withZero = [...runs, run('2026-12-17', 0)];
    const byPace = ids(applyFilter(withZero, f({ sort: 'pace' }), TODAY));
    expect(byPace.slice(0, 3)).toEqual(['2026-12-15', '2026-11-20', '2026-12-16']);
    expect(byPace.at(-1)).toBe('2026-12-17');
  });

  it('totales, texto y lectura robusta', () => {
    const t = totals(applyFilter(runs, f({ dist: 'long' }), TODAY));
    expect(t).toMatchObject({ count: 2, km: 11, paceS: 330 });
    const g = f({ period: '30', dist: 'long', kind: 'gps', tags: ['asfalto', 'tierra'], q: ' costa ' });
    expect(activeCount(g)).toBe(5);
    expect(filterText(g)).toBe('últimos 30 días · 5 a 10 km · GPS · Asfalto/Tierra · «costa»');
    expect(parseFilter({ period: '9', dist: 'xl', kind: 'x', tags: ['lluvia', 'nope', 'asfalto'], q: 'a'.repeat(99), sort: 'pace' })).toEqual({ period: 'all', dist: 'xl', kind: 'all', tags: ['asfalto', 'lluvia'], q: 'a'.repeat(40), sort: 'pace' });
    expect(parseFilter(null)).toEqual(DEFAULT_FILTER);
  });
});
