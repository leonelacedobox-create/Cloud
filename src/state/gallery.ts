import { STORAGE_KEYS } from '@/config/app';
import { addPhoto, parseGalleryPhoto, type GalleryPhoto } from '@/core/body/gallery';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';

/** Línea de tiempo de fotos de progreso (clave propia: las imágenes pesan). */
export const galleryStore = createPersistedStore<GalleryPhoto[]>({
  key: STORAGE_KEYS.gallery,
  version: 1,
  initial: [],
  parse: (d) => (Array.isArray(d) ? d.map(parseGalleryPhoto).filter((x): x is GalleryPhoto => x !== null) : null),
});

/** Guarda la foto de hoy (reemplaza la de hoy si ya había) y devuelve cuántas quedaron. */
export function addGalleryPhoto(dataUrl: string, now = new Date()): number {
  const next = addPhoto(galleryStore.get(), { id: uid(), date: dayKey(now), ts: now.getTime(), dataUrl });
  galleryStore.set(next);
  return next.length;
}

export const deleteGalleryPhoto = (id: string) => galleryStore.set((l) => l.filter((p) => p.id !== id));
