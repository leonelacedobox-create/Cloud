import { dataUrlToBlob, oversized, photoInventory, PHOTO_OPTS, worthIt, type StoredPhoto } from '@/core/media/budget';
import { compressImage, dataUrlBytes } from '@/core/media/image';
import { updateAllowed } from '@/core/pwa/update';
import { flushAllStores } from '@/core/storage/persisted';
import { saveUndoPoint } from './backup';
import { logInbox } from './events';
import { galleryStore } from './gallery';
import { photosStore } from './photos';
import { runStore } from './run';
import { simActive } from './simFlag';
import { int } from '@/core/format/number';

/** Fotos guardadas ahora. */
export const storedPhotos = (): StoredPhoto[] => photoInventory({ photos: photosStore.get(), gallery: galleryStore.get() });

export type RecompressOutcome = { ok: true; touched: number; before: number; after: number; failed: number } | { ok: false; error: string };

/** Escribe la versión nueva de cada foto en su lugar (sin tocar fecha ni id). */
function put(p: StoredPhoto, u: string) {
  if (p.slot === 'gallery') galleryStore.set((l) => l.map((g) => (g.id === p.ref ? { ...g, dataUrl: u } : g)));
  else if (p.ref === 'avatar') photosStore.set((s) => ({ ...s, avatar: u }));
  else if (p.ref === 'banner') photosStore.set((s) => ({ ...s, banner: u }));
  else if (p.ref === 'day1' || p.ref === 'current') {
    const slot = p.ref;
    photosStore.set((s) => (s[slot] ? { ...s, [slot]: { ...s[slot], dataUrl: u } } : s));
  }
}

/**
 * Vuelve a comprimir fotos con el tope de su clase (WebP donde se puede, sin metadatos). Solo reemplaza si ahorra
 * al menos 10 %. `all`: todas, con punto para deshacer (manual); si no, solo las pasadas de su tope (automático, sin
 * pisar el punto para deshacer de una importación).
 */
export async function recompressPhotos(o: { all?: boolean; encode?: typeof compressImage } = {}): Promise<RecompressOutcome> {
  if (!updateAllowed(runStore.get().status)) return { ok: false, error: 'Terminá la carrera antes.' };
  const list = storedPhotos();
  const todo = o.all ? list : oversized(list);
  if (!todo.length) return { ok: true, touched: 0, before: 0, after: 0, failed: 0 };
  if (o.all && !(await saveUndoPoint())) return { ok: false, error: 'No se pudo guardar una copia para deshacer. Exportá un respaldo primero.' };
  const encode = o.encode ?? compressImage;
  let touched = 0;
  let before = 0;
  let after = 0;
  let failed = 0;
  for (const p of todo) {
    try {
      const u = await encode(dataUrlToBlob(p.dataUrl), PHOTO_OPTS[p.slot]);
      if (!worthIt(p.bytes, u)) continue;
      put(p, u);
      touched++;
      before += p.bytes;
      after += dataUrlBytes(u);
    } catch {
      failed++;
    }
  }
  if (touched) flushAllStores();
  return { ok: true, touched, before, after, failed };
}

/** Al arrancar: si entraron fotos muy pesadas (respaldo viejo o editado), se achican solas y queda anotado. */
export async function shrinkOversizedPhotos(now = new Date()): Promise<number> {
  if (simActive() || !oversized(storedPhotos()).length) return 0;
  const r = await recompressPhotos();
  if (!r.ok || !r.touched) return 0;
  const kb = (n: number) => `${int(n / 1024)} KB`;
  logInbox({ ts: now.getTime(), tone: 'ok', title: `${r.touched} foto${r.touched === 1 ? '' : 's'} achicada${r.touched === 1 ? '' : 's'}`, body: `Venían pasadas de tamaño: ${kb(r.before)} → ${kb(r.after)}. Se ven igual en el teléfono.` });
  return r.touched;
}
