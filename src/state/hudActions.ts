import { FOOD_PRESETS, type FoodPreset } from '@/core/food/presets';
import { foodIdOf, type HudActionId } from '@/core/hud/actions';
import { startCraving } from './cravings';
import { startFocus } from './focus';
import { addFood, addWater } from './days';
import { notify } from './notify';
import { openWeigh } from './sheets';
import { setTab } from './ui';

export type HudTone = 'water' | 'brand' | 'alert' | 'active';

export interface HudAction {
  id: HudActionId;
  /** valor grande del botón */
  big: string;
  /** rótulo chico */
  label: string;
  tone: HudTone;
  /** dos toques: registra calorías, un toque accidental no puede sumar */
  confirm: boolean;
  run(): void;
}

const water = (ml: number) => () => {
  addWater(ml);
  notify({ tone: 'water', title: `+${ml} ml`, body: 'Agua registrada.', key: 'hud-water' });
};

const STATIC: Record<string, Omit<HudAction, 'id'>> = {
  water250: { big: '+250', label: 'ml agua', tone: 'water', confirm: false, run: water(250) },
  water500: { big: '+500', label: 'ml agua', tone: 'water', confirm: false, run: water(500) },
  weight: { big: 'KG', label: 'Pesaje', tone: 'brand', confirm: false, run: openWeigh },
  run: { big: '▶', label: 'Correr', tone: 'brand', confirm: false, run: () => setTab('run') },
  craving: { big: '⚠', label: 'Antojo', tone: 'alert', confirm: false, run: startCraving },
  focus: { big: '◎', label: 'Enfoque', tone: 'brand', confirm: false, run: () => startFocus() },
};

/** Catálogo de comidas elegibles: atajos propios primero, después los de fábrica. */
export const foodCatalog = (mine: readonly FoodPreset[]): FoodPreset[] => [...mine, ...FOOD_PRESETS.filter((p) => !mine.some((m) => m.id === p.id))];

/** Convierte ids guardados en acciones; una comida que ya no existe se omite. */
export function resolveHudActions(ids: readonly HudActionId[], foods: readonly FoodPreset[]): HudAction[] {
  const out: HudAction[] = [];
  for (const id of ids) {
    const fid = foodIdOf(id);
    if (fid === null) {
      const s = STATIC[id];
      if (s) out.push({ id, ...s });
      continue;
    }
    const f = foods.find((x) => x.id === fid);
    if (!f) continue;
    out.push({
      id,
      big: `+${f.kcal}`,
      label: f.label,
      tone: 'active',
      confirm: true,
      run: () => {
        addFood({ kcal: f.kcal, label: f.label, p: f.p, c: f.c, f: f.f });
        notify({ tone: 'active', title: `+${f.kcal} kcal`, body: `${f.label} registrado desde el HUD.`, key: 'hud-food' });
      },
    });
  }
  return out;
}

export const STATIC_LABEL: Record<string, string> = {
  water250: '+250 ml de agua',
  water500: '+500 ml de agua',
  weight: 'Registrar peso',
  run: 'Ir a correr',
  craving: 'Protocolo antojo',
  focus: 'Modo enfoque total',
};
