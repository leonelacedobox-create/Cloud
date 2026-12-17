import { STORAGE_KEYS } from '@/config/app';
import type { FoodPreset } from '@/core/food/presets';
import { uid } from '@/core/id';
import { createPersistedStore } from '@/core/storage/persisted';
import type { DaysState, FoodEntry } from './days';

/** Atajos propios del operador (mismo formato que los de fábrica). */
export type Shortcut = FoodPreset;

const num = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);

export function parseShortcuts(d: unknown): Shortcut[] | null {
  if (!Array.isArray(d)) return null;
  return d.filter(
    (s): s is Shortcut =>
      !!s && typeof s.id === 'string' && typeof s.label === 'string' && num(s.kcal) && num(s.p) && num(s.c) && num(s.f),
  );
}

export const shortcutsStore = createPersistedStore<Shortcut[]>({
  key: STORAGE_KEYS.foods,
  version: 1,
  initial: [],
  parse: parseShortcuts,
});

export const MAX_SHORTCUTS = 12;

export function addShortcut(e: Pick<FoodEntry, 'kcal' | 'label' | 'p' | 'c' | 'f'>) {
  const label = e.label?.trim();
  if (!label) return;
  shortcutsStore.set((l) =>
    [
      { id: uid(), label, kcal: e.kcal, p: e.p ?? 0, c: e.c ?? 0, f: e.f ?? 0 },
      ...l.filter((s) => s.label.toLowerCase() !== label.toLowerCase()),
    ].slice(0, MAX_SHORTCUTS),
  );
}

export const removeShortcut = (id: string) => shortcutsStore.set((l) => l.filter((s) => s.id !== id));

/** Últimas comidas con nombre (distintas), de la más reciente a la más vieja. */
export function recentFoods(days: DaysState, n = 4, exclude: readonly string[] = []): Shortcut[] {
  const seen = new Set(exclude.map((x) => x.toLowerCase()));
  const all = Object.values(days)
    .flatMap((d) => d.food)
    .filter((f) => f.label)
    .sort((a, b) => b.ts - a.ts);
  const out: Shortcut[] = [];
  for (const f of all) {
    const key = f.label!.toLowerCase();
    if (seen.has(key)) continue;
    seen.add(key);
    out.push({ id: `recent:${f.id}`, label: f.label!, kcal: f.kcal, p: f.p ?? 0, c: f.c ?? 0, f: f.f ?? 0 });
    if (out.length >= n) break;
  }
  return out;
}
