import { describe, expect, it } from 'vitest';
import { dataUrlToBlob, oversized, photoInventory, photoTotals, pickError, PHOTO_OPTS, worthIt } from './budget';

const img = (kb: number, mime = 'image/jpeg') => `data:${mime};base64,${'A'.repeat(Math.round((kb * 1024 * 4) / 3))}`;

describe('fotos guardadas (C2 0.0.87)', () => {
  const inv = photoInventory({
    photos: { avatar: img(20, 'image/webp'), banner: null, day1: { dataUrl: img(300) }, current: { dataUrl: img(100) } },
    gallery: [{ id: 'g1', dataUrl: img(21, 'image/webp') }, { id: 'g2', dataUrl: img(60) }, { id: 'roto', dataUrl: 'hola' }],
  });
  it('inventario con peso, tope y formato de cada una (las rotas no cuentan)', () => {
    expect(inv.map((p) => [p.slot, p.ref, p.mime])).toEqual([
      ['avatar', 'avatar', 'image/webp'],
      ['control', 'day1', 'image/jpeg'],
      ['control', 'current', 'image/jpeg'],
      ['gallery', 'g1', 'image/webp'],
      ['gallery', 'g2', 'image/jpeg'],
    ]);
    expect(inv[1]!.bytes).toBeCloseTo(300 * 1024, -2);
    expect(inv[1]!.budget).toBe(PHOTO_OPTS.control.maxBytes);
  });
  it('pasadas de su tope (con 25 % de margen) y totales por clase', () => {
    expect(oversized(inv).map((p) => p.ref)).toEqual(['day1', 'g2']);
    const t = photoTotals(inv);
    expect(t.count).toBe(5);
    expect(t.over).toBe(2);
    expect(t.bySlot.control.count).toBe(2);
    expect(t.bySlot.banner).toEqual({ count: 0, bytes: 0 });
  });
  it('solo se reemplaza si la nueva es válida y ahorra al menos 10 %', () => {
    expect(worthIt(100 * 1024, img(85))).toBe(true);
    expect(worthIt(100 * 1024, img(95))).toBe(false);
    expect(worthIt(100 * 1024, 'data:,')).toBe(false);
  });
  it('data URL a Blob sin red', async () => {
    const b = dataUrlToBlob('data:image/png;base64,iVBORw0KGgo=');
    expect(b.type).toBe('image/png');
    expect(b.size).toBe(8);
    expect(new Uint8Array(await b.arrayBuffer())[1]).toBe(0x50); // P de PNG
  });
  it('errores al elegir, en palabras del operador', () => {
    expect(pickError({ type: 'image/heic', name: 'IMG_1.HEIC', size: 2e6 })).toMatch(/HEIC/);
    expect(pickError({ type: '', name: 'foto.heif', size: 2e6 })).toMatch(/HEIC/);
    expect(pickError({ type: 'image/jpeg', name: 'a.jpg', size: 50e6 })).toMatch(/40 MB/);
    expect(pickError({ type: 'application/pdf', name: 'a.pdf', size: 1 })).toBe('Eso no es una imagen.');
    expect(pickError({ type: 'image/jpeg', name: 'a.jpg', size: 1 })).toMatch(/dañado/);
  });
});
