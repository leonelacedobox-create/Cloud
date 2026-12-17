import { PHOTO_OPTS } from '@/core/media/budget';
import { daysBetween, isDayKey, type DayKey } from '@/core/time/dates';

/** Una foto de la línea de tiempo de progreso. */
export interface GalleryPhoto {
  id: string;
  date: DayKey;
  ts: number;
  dataUrl: string;
}

/** Tope de fotos guardadas: localStorage es chico (~5 MB) y lo comparten carreras, días y fuerza. */
export const GALLERY_CAP = 20;
/** Miniatura chica: ~22 KB por foto, 20 fotos ≈ 0,6 MB. */
export const GALLERY_OPTS = PHOTO_OPTS.gallery;
/** Cada cuánto toca foto. */
export const PHOTO_EVERY_DAYS = 7;

const isImg = (v: unknown): v is string => typeof v === 'string' && v.startsWith('data:image/');

export function parseGalleryPhoto(v: unknown): GalleryPhoto | null {
  const p = v as Partial<GalleryPhoto> | null;
  if (!p || typeof p !== 'object') return null;
  if (typeof p.id !== 'string' || !p.id || !isDayKey(p.date) || typeof p.ts !== 'number' || !Number.isFinite(p.ts) || !isImg(p.dataUrl)) return null;
  return { id: p.id, date: p.date, ts: p.ts, dataUrl: p.dataUrl };
}

export const sortGallery = (l: readonly GalleryPhoto[]) => [...l].sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : a.ts - b.ts));

/**
 * Recorta a `cap` fotos sin romper la línea de tiempo: la primera y la última quedan siempre;
 * sale la intermedia cuyos vecinos quedan más cerca (la que menos información aporta). Empate: la más vieja.
 */
export function thinGallery(list: readonly GalleryPhoto[], cap = GALLERY_CAP): GalleryPhoto[] {
  const out = sortGallery(list);
  while (out.length > Math.max(2, cap)) {
    let best = 1;
    let bestSpan = Infinity;
    for (let i = 1; i < out.length - 1; i++) {
      const span = daysBetween(out[i - 1]!.date, out[i + 1]!.date);
      if (span < bestSpan) {
        bestSpan = span;
        best = i;
      }
    }
    out.splice(best, 1);
  }
  return out;
}

/** Agrega la foto del día: una por día (la nueva reemplaza la de esa fecha) y respeta el tope. */
export function addPhoto(list: readonly GalleryPhoto[], p: GalleryPhoto, cap = GALLERY_CAP): GalleryPhoto[] {
  return thinGallery([...list.filter((x) => x.date !== p.date), p], cap);
}

/** Días desde la última foto (de la galería o de control), o null si no hay ninguna. */
export function daysSinceLast(dates: readonly DayKey[], today: DayKey): number | null {
  const past = dates.filter((d) => d <= today);
  if (!past.length) return null;
  const last = past.reduce((a, b) => (b > a ? b : a));
  return daysBetween(last, today);
}

export type PhotoDue = { level: 'none' } | { level: 'due'; days: number } | { level: 'ok'; days: number; next: number };

/** ¿Toca foto? Sin ninguna, o con la última de hace una semana o más. */
export function photoDue(dates: readonly DayKey[], today: DayKey, every = PHOTO_EVERY_DAYS): PhotoDue {
  const d = daysSinceLast(dates, today);
  if (d === null) return { level: 'none' };
  return d >= every ? { level: 'due', days: d } : { level: 'ok', days: d, next: every - d };
}

export interface TimelineItem {
  key: string;
  date: DayKey;
  dataUrl: string;
  /** id en la galería (las fotos de control no se borran desde acá) */
  id?: string;
  tag?: 'Día 1' | 'Actual';
}

/** Galería + fotos de control en una sola línea de tiempo, de la más vieja a la más nueva, sin repetidas. */
export function timelineItems(
  gallery: readonly GalleryPhoto[],
  controls: { day1: { date: DayKey; dataUrl: string } | null; current: { date: DayKey; dataUrl: string } | null },
): TimelineItem[] {
  const items: TimelineItem[] = gallery.map((g) => ({ key: g.id, date: g.date, dataUrl: g.dataUrl, id: g.id }));
  const seen = new Set(items.map((i) => i.dataUrl));
  for (const [slot, tag] of [
    ['day1', 'Día 1'],
    ['current', 'Actual'],
  ] as const) {
    const c = controls[slot];
    if (!c || seen.has(c.dataUrl)) continue;
    seen.add(c.dataUrl);
    items.push({ key: `ctl-${slot}`, date: c.date, dataUrl: c.dataUrl, tag });
  }
  // a igual fecha, el Día 1 de control va primero y la Actual al final
  const rank = (i: TimelineItem) => (i.tag === 'Día 1' ? 0 : i.tag === 'Actual' ? 2 : 1);
  return items.sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : rank(a) - rank(b)));
}

export interface Comparison {
  days: number;
  kg: number;
  /** kg por semana (null con menos de 7 días: el ritmo de 3 días es ruido de agua) */
  perWeek: number | null;
}

/** Cuánto cambió entre dos fotos. */
export function comparison(a: { date: DayKey; kg: number }, b: { date: DayKey; kg: number }): Comparison {
  const days = daysBetween(a.date, b.date);
  const kg = Math.round((b.kg - a.kg) * 10) / 10;
  return { days, kg, perWeek: days >= 7 ? Math.round(((b.kg - a.kg) / days) * 7 * 100) / 100 : null };
}

/** Índices por defecto para comparar: la más vieja contra la más nueva. */
export const defaultPair = (n: number): [number, number] | null => (n >= 2 ? [0, n - 1] : null);
