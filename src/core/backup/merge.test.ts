import { describe, expect, it } from 'vitest';
import { mergeById, mergeCravings, mergeDay, mergeDays, mergePhotos, mergeRecord, mergeWeights, unionBy } from './merge';

describe('combinar respaldo con el teléfono', () => {
  it('unión por clave: gana lo actual salvo que se diga otra cosa', () => {
    const r = unionBy([{ k: 'a', v: 1 }], [{ k: 'a', v: 2 }, { k: 'b', v: 3 }], (x) => x.k);
    expect(r).toEqual([{ k: 'a', v: 1 }, { k: 'b', v: 3 }]);
  });
  it('pesajes: uno por día, el más reciente manda, ordenados', () => {
    const cur = [{ date: '2026-12-02', kg: 90, ts: 5 }, { date: '2026-12-05', kg: 89, ts: 9 }];
    const inc = [{ date: '2026-12-01', kg: 91, ts: 1 }, { date: '2026-12-02', kg: 90.4, ts: 7 }, { date: '2026-12-05', kg: 88, ts: 2 }];
    expect(mergeWeights(cur, inc)).toEqual([
      { date: '2026-12-01', kg: 91, ts: 1 },
      { date: '2026-12-02', kg: 90.4, ts: 7 },
      { date: '2026-12-05', kg: 89, ts: 9 },
    ]);
  });
  it('carreras por id, sin duplicar, en orden', () => {
    const r = mergeById([{ id: 'b', t: 2 }], [{ id: 'a', t: 1 }, { id: 'b', t: 99 }], (x, y) => x.t - y.t);
    expect(r).toEqual([{ id: 'a', t: 1 }, { id: 'b', t: 2 }]);
  });
  it('un día en los dos: comidas unidas, agua mayor, sueño y marcas de cualquiera', () => {
    type Day = { food: { id: string; ts: number; kcal: number }[]; waterMl: number; sleepH: number | null; checks: Record<string, boolean> };
    const a: Day = { food: [{ id: 'x', ts: 3, kcal: 500 }], waterMl: 1500, sleepH: null, checks: { steps: false, walk: true } };
    const b: Day = { food: [{ id: 'y', ts: 1, kcal: 300 }, { id: 'x', ts: 3, kcal: 500 }], waterMl: 2000, sleepH: 7, checks: { steps: true } };
    expect(mergeDay(a, b)).toEqual({ food: [b.food[0], a.food[0]], waterMl: 2000, sleepH: 7, checks: { steps: true, walk: true } });
    const d = mergeDays({ '2026-12-02': a }, { '2026-12-01': b, '2026-12-02': b });
    expect(Object.keys(d).sort()).toEqual(['2026-12-01', '2026-12-02']);
    expect(d['2026-12-01']).toBe(b);
    expect(d['2026-12-02']!.food).toHaveLength(2);
  });
  it('veredictos: manda el teléfono, el respaldo completa', () => {
    expect(mergeRecord({ a: 1 }, { a: 2, b: 3 })).toEqual({ a: 1, b: 3 });
  });
  it('antojos: bitácora unida, protocolo activo del teléfono', () => {
    type C = { active: number | null; log: { ts: number; outcome: string }[] };
    const cur: C = { active: 50, log: [{ ts: 3, outcome: 'gave' }] };
    const inc: C = { active: null, log: [{ ts: 1, outcome: 'resisted' }, { ts: 3, outcome: 'gave' }] };
    const r = mergeCravings(cur, inc);
    expect(r).toEqual({ active: 50, log: [{ ts: 1, outcome: 'resisted' }, { ts: 3, outcome: 'gave' }] });
  });
  it('fotos: día 1 más viejo, actual más nueva, avatar del teléfono', () => {
    const p = (date: string) => ({ dataUrl: 'data:image/jpeg;base64,' + date, date });
    type P = { avatar: string | null; day1: ReturnType<typeof p> | null; current: ReturnType<typeof p> | null };
    const cur: P = { avatar: null, day1: p('2026-11-01'), current: p('2026-12-01') };
    const r = mergePhotos(cur, { avatar: 'data:image/png;x', day1: p('2026-10-01'), current: p('2026-11-20') });
    expect(r.avatar).toBe('data:image/png;x');
    expect(r.day1!.date).toBe('2026-10-01');
    expect(r.current!.date).toBe('2026-12-01');
  });
});

describe('frases al combinar', async () => {
  const { mergePhrases } = await import('./merge');
  it('une por categoría sin duplicar (sin importar mayúsculas); modo del teléfono; lema si no hay', () => {
    const cur = { mine: { behind: ['Corré.'], craving: [] as string[] }, mode: 'mine', motto: '' };
    const inc = { mine: { behind: ['corré.', 'Sin pausa.'], craving: ['Agua.'] }, mode: 'mix', motto: 'ACERO' };
    expect(mergePhrases(cur, inc)).toEqual({ mine: { behind: ['Corré.', 'Sin pausa.'], craving: ['Agua.'] }, mode: 'mine', motto: 'ACERO' });
  });
  it('une las frases del sistema calladas de los dos lados', () => {
    const cur = { mine: {}, off: ['A'], mode: 'mix', motto: '' };
    const inc = { mine: {}, off: ['B', 'A'], mode: 'mix', motto: '' };
    expect(mergePhrases(cur, inc).off).toEqual(['A', 'B']);
  });
});
