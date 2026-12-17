import { PHOTO_OPTS } from '@/core/media/budget';
import { daysBetween, type DayKey } from '@/core/time/dates';

/** Tinte del banner: la foto propia pasada por el filtro del HUD. */
export type BannerTint = 'color' | 'mono' | 'alert' | 'active' | 'ok';
export const BANNER_TINTS: readonly { value: BannerTint; label: string }[] = [
  { value: 'mono', label: 'Gris' },
  { value: 'alert', label: 'Rojo' },
  { value: 'active', label: 'Ámbar' },
  { value: 'ok', label: 'Verde' },
  { value: 'color', label: 'Color' },
];
export const isBannerTint = (v: unknown): v is BannerTint => BANNER_TINTS.some((t) => t.value === v);

export const BANNER_TITLE_MAX = 28;
export const BANNER_MOTTO_MAX = 64;
/** Imagen del banner: ancha y liviana (~48 KB). */
export const BANNER_OPTS = PHOTO_OPTS.banner;

/** Texto limpio: sin saltos ni espacios de más, recortado al tope. */
export const cleanBannerText = (s: string, max: number) => s.replace(/\s+/g, ' ').trimStart().slice(0, max);

export interface BannerStats {
  /** día de misión (el primero es 1) */
  day: number;
  daysLeft: number;
  leftKg: number;
  /** avance en kg (0..1) */
  pct: number;
}

export function bannerStats(i: { start: DayKey; today: DayKey; deadline: DayKey; startKg: number; currentKg: number; targetKg: number }): BannerStats {
  const total = Math.max(0.1, i.startKg - i.targetKg);
  const leftKg = Math.max(0, Math.round((i.currentKg - i.targetKg) * 10) / 10);
  return {
    day: Math.max(1, daysBetween(i.start, i.today) + 1),
    daysLeft: Math.max(0, daysBetween(i.today, i.deadline)),
    leftKg,
    pct: Math.min(1, Math.max(0, (i.startKg - i.currentKg) / total)),
  };
}
