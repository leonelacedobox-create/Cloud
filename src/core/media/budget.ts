import type { CompressOptions } from './image';
import { dataUrlBytes } from './image';

/** Dónde vive cada foto guardada. */
export type PhotoSlot = 'avatar' | 'control' | 'banner' | 'gallery';

/** Un solo lugar para el tamaño y el tope de cada clase de foto (lo usan el selector y la recompresión). */
export const PHOTO_OPTS: Readonly<Record<PhotoSlot, CompressOptions & { maxBytes: number }>> = {
  avatar: { max: 256, quality: 0.8, square: true, maxBytes: 24 * 1024 },
  control: { max: 720, quality: 0.7, maxBytes: 120 * 1024 },
  banner: { max: 960, quality: 0.65, maxBytes: 48 * 1024 },
  gallery: { max: 360, quality: 0.6, maxBytes: 22 * 1024 },
};

export const SLOT_LABEL: Record<PhotoSlot, string> = { avatar: 'Avatar', control: 'Control', banner: 'Banner', gallery: 'Galería' };

/** Más que esto sobre el tope = vino de afuera (respaldo viejo o editado) y se recomprime solo. */
export const OVERSIZE = 1.25;
/** Recomprimir solo si ahorra al menos esto: re-codificar por 2 % pierde calidad sin ganar lugar. */
export const MIN_GAIN = 0.1;
/** Archivos más grandes no se intentan decodificar (memoria del teléfono). */
export const MAX_INPUT_BYTES = 40 * 1024 * 1024;

export interface StoredPhoto {
  slot: PhotoSlot;
  /** avatar | banner | day1 | current | id de la galería */
  ref: string;
  dataUrl: string;
  bytes: number;
  budget: number;
  /** image/webp, image/jpeg… */
  mime: string;
}

const isImg = (v: unknown): v is string => typeof v === 'string' && v.startsWith('data:image/');
const mimeOf = (u: string) => u.slice(5, u.indexOf(';') > 0 ? u.indexOf(';') : u.indexOf(','));

export interface PhotoSources {
  photos: { avatar: string | null; banner: string | null; day1: { dataUrl: string } | null; current: { dataUrl: string } | null };
  gallery: readonly { id: string; dataUrl: string }[];
}

/** Todas las fotos guardadas, con su peso y su tope. */
export function photoInventory(s: PhotoSources): StoredPhoto[] {
  const out: StoredPhoto[] = [];
  const add = (slot: PhotoSlot, ref: string, u: unknown) => {
    if (!isImg(u)) return;
    out.push({ slot, ref, dataUrl: u, bytes: dataUrlBytes(u), budget: PHOTO_OPTS[slot].maxBytes, mime: mimeOf(u) });
  };
  add('avatar', 'avatar', s.photos.avatar);
  add('banner', 'banner', s.photos.banner);
  add('control', 'day1', s.photos.day1?.dataUrl);
  add('control', 'current', s.photos.current?.dataUrl);
  for (const g of s.gallery) add('gallery', g.id, g.dataUrl);
  return out;
}

export const oversized = (list: readonly StoredPhoto[], k = OVERSIZE) => list.filter((p) => p.bytes > p.budget * k);

/** ¿Vale la pena reemplazar? Solo si la nueva es válida y ahorra al menos MIN_GAIN. */
export const worthIt = (before: number, after: string) => after.startsWith('data:image/') && dataUrlBytes(after) > 0 && dataUrlBytes(after) <= before * (1 - MIN_GAIN);

export function photoTotals(list: readonly StoredPhoto[]) {
  const bySlot = Object.fromEntries((Object.keys(PHOTO_OPTS) as PhotoSlot[]).map((k) => [k, { count: 0, bytes: 0 }])) as Record<PhotoSlot, { count: number; bytes: number }>;
  for (const p of list) {
    bySlot[p.slot].count++;
    bySlot[p.slot].bytes += p.bytes;
  }
  return { count: list.length, bytes: list.reduce((a, p) => a + p.bytes, 0), bySlot, over: oversized(list).length };
}

/** Data URL → Blob sin fetch (sin depender de la política de contenido). */
export function dataUrlToBlob(u: string): Blob {
  const comma = u.indexOf(',');
  const head = u.slice(0, comma);
  const body = u.slice(comma + 1);
  const mime = head.slice(5).split(';')[0] || 'application/octet-stream';
  if (!head.includes(';base64')) return new Blob([decodeURIComponent(body)], { type: mime });
  const bin = atob(body);
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return new Blob([bytes], { type: mime });
}

/** Por qué no se pudo leer una imagen elegida, en palabras del operador. */
export function pickError(file: { type: string; name: string; size: number }): string {
  if (file.size > MAX_INPUT_BYTES) return 'Imagen demasiado grande (más de 40 MB). Elegí otra o sacala con la cámara.';
  if (/hei[cf]/i.test(file.type) || /\.hei[cf]$/i.test(file.name)) return 'Formato HEIC: este navegador no lo lee. Elegí JPG o PNG, o sacá la foto con la cámara desde la app.';
  if (file.type && !file.type.startsWith('image/')) return 'Eso no es una imagen.';
  return 'No se pudo leer la imagen (¿archivo dañado?). Probá con otra.';
}
