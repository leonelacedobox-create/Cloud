import type { Macros } from './macros';

export interface FoodPreset extends Macros {
  id: string;
  label: string;
  kcal: number;
}

/** Atajos de fábrica: porciones típicas, valores aproximados. */
export const FOOD_PRESETS: readonly FoodPreset[] = [
  { id: 'egg', label: 'Huevo', kcal: 78, p: 6.3, c: 0.6, f: 5.3 },
  { id: 'chicken', label: 'Pechuga 150 g', kcal: 248, p: 46, c: 0, f: 5.4 },
  { id: 'rice', label: 'Arroz 150 g cocido', kcal: 195, p: 4, c: 42, f: 0.5 },
  { id: 'banana', label: 'Banana', kcal: 105, p: 1.3, c: 27, f: 0.4 },
  { id: 'whey', label: 'Whey 30 g', kcal: 120, p: 24, c: 3, f: 1.5 },
  { id: 'yogurt', label: 'Yogur descremado', kcal: 90, p: 8, c: 12, f: 0.5 },
  { id: 'bread', label: 'Pan 1 rebanada', kcal: 75, p: 2.5, c: 14, f: 1 },
  { id: 'coffee', label: 'Café con leche', kcal: 60, p: 3, c: 5, f: 3 },
];
