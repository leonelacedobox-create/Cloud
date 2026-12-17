import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { addPhoto, comparison, daysSinceLast, defaultPair, parseGalleryPhoto, photoDue, thinGallery, timelineItems, type GalleryPhoto } from './gallery';

const img = (n: number | string) => `data:image/webp;base64,${n}`;
const ph = (date: string, id = date): GalleryPhoto => ({ id, date, ts: Date.parse(`${date}T12:00:00`), dataUrl: img(id) });

describe('galería de progreso', () => {
  it('valida cada foto', () => {
    expect(parseGalleryPhoto(ph('2026-01-01'))).not.toBeNull();
    expect(parseGalleryPhoto({ ...ph('2026-01-01'), dataUrl: 'http://x' })).toBeNull();
    expect(parseGalleryPhoto({ ...ph('2026-01-01'), date: '01/01' })).toBeNull();
    expect(parseGalleryPhoto(null)).toBeNull();
  });

  it('una por día: la nueva reemplaza la de esa fecha', () => {
    const l = addPhoto([ph('2026-01-01', 'a'), ph('2026-01-08', 'b')], ph('2026-01-08', 'c'));
    expect(l.map((p) => p.id)).toEqual(['a', 'c']);
  });

  it('el tope saca la intermedia más pegada y deja primera y última', () => {
    const l = ['2026-01-01', '2026-01-08', '2026-01-10', '2026-01-15', '2026-01-22'].map((d) => ph(d));
    const t = thinGallery(l, 4);
    // 01-08 y 01-10 están pegadas: sale la que deja los vecinos más cerca (01-10: 08→15 = 7 días)
    expect(t.map((p) => p.date)).toEqual(['2026-01-01', '2026-01-08', '2026-01-15', '2026-01-22']);
    const many = Array.from({ length: 60 }, (_, i) => ph(addDays('2026-01-01', i)));
    const k = thinGallery(many, 20);
    expect(k).toHaveLength(20);
    expect(k[0]!.date).toBe('2026-01-01');
    expect(k[19]!.date).toBe(addDays('2026-01-01', 59));
  });

  it('días desde la última y cuándo toca', () => {
    expect(daysSinceLast([], '2026-01-10')).toBeNull();
    expect(daysSinceLast(['2026-01-01', '2026-01-05'], '2026-01-10')).toBe(5);
    expect(photoDue([], '2026-01-10')).toEqual({ level: 'none' });
    expect(photoDue(['2026-01-05'], '2026-01-10')).toEqual({ level: 'ok', days: 5, next: 2 });
    expect(photoDue(['2026-01-01'], '2026-01-10')).toEqual({ level: 'due', days: 9 });
  });

  it('suma las fotos de control a la línea de tiempo sin repetir', () => {
    const g = [ph('2026-01-08', 'g1')];
    const t = timelineItems(g, { day1: { date: '2026-01-01', dataUrl: img('d1') }, current: { date: '2026-01-08', dataUrl: img('g1') } });
    expect(t.map((i) => [i.date, i.tag ?? i.id])).toEqual([
      ['2026-01-01', 'Día 1'],
      ['2026-01-08', 'g1'],
    ]);
  });
});

describe('comparador antes / después', () => {
  it('días, kg y ritmo semanal', () => {
    expect(comparison({ date: '2026-01-01', kg: 100 }, { date: '2026-01-29', kg: 96.4 })).toEqual({ days: 28, kg: -3.6, perWeek: -0.9 });
    expect(comparison({ date: '2026-01-01', kg: 100 }, { date: '2026-01-04', kg: 99 }).perWeek).toBeNull();
  });
  it('por defecto: la más vieja contra la más nueva', () => {
    expect(defaultPair(1)).toBeNull();
    expect(defaultPair(5)).toEqual([0, 4]);
  });
});
