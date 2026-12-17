import { describe, expect, it } from 'vitest';
import { PHOTO_OPTS } from '@/core/media/budget';
import { galleryStore } from './gallery';
import { recompressPhotos, storedPhotos } from './media';
import { photosStore } from './photos';

const img = (kb: number, mime = 'image/jpeg') => `data:${mime};base64,${'A'.repeat(Math.round((kb * 1024) / 3) * 4)}`;

describe('recompresión de fotos guardadas (C2 0.0.87)', () => {
  it('automática: solo las pasadas de su tope, y solo si ahorra; id y fecha intactos', async () => {
    photosStore.set({ avatar: img(20, 'image/webp'), banner: null, day1: { dataUrl: img(400), date: '2026-11-01' }, current: null });
    galleryStore.set([
      { id: 'g1', date: '2026-12-01', ts: 1, dataUrl: img(60) },
      { id: 'g2', date: '2026-12-08', ts: 2, dataUrl: img(40) },
    ]);
    const seen: number[] = [];
    // codificador de juguete: devuelve el tope exacto de la clase (la de g2 «no achica»)
    const encode = async (b: Blob, o: { maxBytes?: number }) => {
      seen.push(b.size);
      return b.size < 45 * 1024 ? img(39) : img(Math.round((o.maxBytes ?? 0) / 1024), 'image/webp');
    };
    const r = await recompressPhotos({ encode: encode as never });
    expect(r).toMatchObject({ ok: true, touched: 2, failed: 0 });
    expect(seen).toHaveLength(3); // day1, g1, g2: el avatar está en tope
    const after = storedPhotos();
    expect(after.find((p) => p.ref === 'day1')!.bytes).toBeLessThanOrEqual(PHOTO_OPTS.control.maxBytes + 8);
    expect(after.find((p) => p.ref === 'day1')!.mime).toBe('image/webp');
    expect(photosStore.get().day1!.date).toBe('2026-11-01');
    expect(galleryStore.get().map((g) => [g.id, g.date])).toEqual([['g1', '2026-12-01'], ['g2', '2026-12-08']]);
    expect(after.find((p) => p.ref === 'g2')!.mime).toBe('image/jpeg'); // no ahorraba 10 %: quedó como estaba
  });
  it('si una foto no se puede leer, sigue con las demás', async () => {
    galleryStore.set([{ id: 'g1', date: '2026-12-01', ts: 1, dataUrl: img(60) }]);
    photosStore.set({ avatar: img(80), banner: null, day1: null, current: null });
    const r = await recompressPhotos({ encode: (async (b: Blob) => { if (b.size > 70 * 1024) throw new Error('x'); return img(10, 'image/webp'); }) as never });
    expect(r).toMatchObject({ ok: true, touched: 1, failed: 1 });
  });
  it('manual (todas) exige punto para deshacer: sin bóveda no toca nada', async () => {
    photosStore.set({ avatar: img(80), banner: null, day1: null, current: null });
    const r = await recompressPhotos({ all: true, encode: (async () => img(5)) as never });
    expect(r.ok).toBe(false);
    expect(storedPhotos()[0]!.bytes).toBeGreaterThan(70 * 1024);
  });
});
