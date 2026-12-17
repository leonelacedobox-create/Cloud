/** Macronutrientes en gramos. */
export interface Macros {
  p: number; // proteína
  c: number; // carbohidratos
  f: number; // grasa
}

export const KCAL_PER_G = { p: 4, c: 4, f: 9 } as const;

export const kcalFromMacros = (m: Partial<Macros>) => (m.p ?? 0) * KCAL_PER_G.p + (m.c ?? 0) * KCAL_PER_G.c + (m.f ?? 0) * KCAL_PER_G.f;

export function sumMacros(list: readonly Partial<Macros>[]): Macros {
  const out = { p: 0, c: 0, f: 0 };
  for (const m of list) {
    out.p += m.p ?? 0;
    out.c += m.c ?? 0;
    out.f += m.f ?? 0;
  }
  return out;
}

/**
 * Objetivos para déficit agresivo, sobre el peso META (proxy de masa magra:
 * con sobrepeso, calcular sobre el peso actual infla la proteína y deja sin carbos).
 * Proteína 1.8 g/kg (piso, preserva músculo), grasa 0.7 g/kg (techo),
 * carbohidratos = lo que queda del límite (techo).
 */
export const PROTEIN_G_PER_KG = 1.8;
export const FAT_G_PER_KG = 0.7;

export function macroTargets(refKg: number, kcalLimit: number): Macros {
  const p = Math.round(Math.min(PROTEIN_G_PER_KG * refKg, 240));
  const f = Math.round(FAT_G_PER_KG * refKg);
  const c = Math.max(0, Math.round((kcalLimit - p * KCAL_PER_G.p - f * KCAL_PER_G.f) / KCAL_PER_G.c));
  return { p, c, f };
}

export interface FoodInput {
  label: string;
  kcal: number | null;
  p: number | null;
  c: number | null;
  f: number | null;
}

export type FoodResult =
  | { ok: true; value: { kcal: number; label?: string } & Partial<Macros> }
  | { ok: false; error: string };

const MAX_KCAL = 5000;
const MAX_G = 500;

/** Valida una ingesta. Si faltan kcal pero hay macros, las calcula. */
export function validateFood(i: FoodInput): FoodResult {
  for (const k of ['p', 'c', 'f'] as const) {
    const v = i[k];
    if (v !== null && (v < 0 || v > MAX_G)) return { ok: false, error: `Macros entre 0 y ${MAX_G} g.` };
  }
  const hasMacros = i.p !== null || i.c !== null || i.f !== null;
  const kcal = i.kcal ?? (hasMacros ? kcalFromMacros({ p: i.p ?? 0, c: i.c ?? 0, f: i.f ?? 0 }) : null);
  if (kcal === null || kcal <= 0 || kcal > MAX_KCAL) return { ok: false, error: `Entre 1 y ${MAX_KCAL} kcal.` };
  const value: { kcal: number; label?: string } & Partial<Macros> = { kcal: Math.round(kcal) };
  const label = i.label.trim().slice(0, 40);
  if (label) value.label = label;
  if (i.p !== null) value.p = Math.round(i.p * 10) / 10;
  if (i.c !== null) value.c = Math.round(i.c * 10) / 10;
  if (i.f !== null) value.f = Math.round(i.f * 10) / 10;
  return { ok: true, value };
}
