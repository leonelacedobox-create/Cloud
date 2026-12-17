import { STORAGE_KEYS } from '@/config/app';
import { createPersistedStore } from '@/core/storage/persisted';
import { isDayKey, type DayKey } from '@/core/time/dates';

export interface Photo {
  dataUrl: string;
  date: DayKey;
}

export interface PhotoState {
  avatar: string | null;
  day1: Photo | null;
  current: Photo | null;
  /** imagen propia del banner de misión */
  banner: string | null;
}

const EMPTY: PhotoState = { avatar: null, day1: null, current: null, banner: null };

const isImg = (v: unknown): v is string => typeof v === 'string' && v.startsWith('data:image/');
const parsePhoto = (v: unknown): Photo | null => {
  const p = v as Partial<Photo> | null;
  return p && isImg(p.dataUrl) && isDayKey(p.date) ? { dataUrl: p.dataUrl, date: p.date } : null;
};

/** Clave propia: las imágenes son pesadas y no deben reserializarse con otros datos. */
export const photosStore = createPersistedStore<PhotoState>({
  key: STORAGE_KEYS.photos,
  version: 1,
  initial: EMPTY,
  parse: (d) => {
    if (typeof d !== 'object' || d === null) return null;
    const r = d as Record<string, unknown>;
    return { avatar: isImg(r.avatar) ? r.avatar : null, day1: parsePhoto(r.day1), current: parsePhoto(r.current), banner: isImg(r.banner) ? r.banner : null };
  },
});

export const setBannerImage = (dataUrl: string | null) => photosStore.set((s) => ({ ...s, banner: dataUrl }));
export const setAvatar = (dataUrl: string | null) => photosStore.set((s) => ({ ...s, avatar: dataUrl }));
export const setControlPhoto = (slot: 'day1' | 'current', photo: Photo | null) =>
  photosStore.set((s) => ({ ...s, [slot]: photo }));
