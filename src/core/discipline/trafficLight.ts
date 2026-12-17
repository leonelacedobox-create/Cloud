import { hydration } from './hydration';

export type Light = 'green' | 'amber' | 'red';

export interface LightInfo {
  light: Light;
  /** valor corto para mostrar debajo de la luz */
  value: string;
  /** qué hacer (o qué pasó) */
  hint: string;
}

/** Desde esta hora, no haber entrenado ya es rojo. */
export const MOVE_LATE_H = 18;
/** Arriba del 90 % del presupuesto el déficit está en ámbar. */
export const DEFICIT_TIGHT = 0.9;

/** Déficit: rojo si te pasaste, ámbar sin comida registrada o al borde, verde con margen. */
export function deficitLight(eaten: number, foodEntries: number, available: number | null): LightInfo {
  if (available === null) return { light: 'amber', value: '—', hint: 'Sin biometría: no hay límite' };
  if (!foodEntries) return { light: 'amber', value: '0 kcal', hint: 'Registrá lo que comés' };
  const left = Math.round(available - eaten);
  if (left < 0) return { light: 'red', value: `+${-left} kcal`, hint: 'Te pasaste' };
  if (eaten >= available * DEFICIT_TIGHT) return { light: 'amber', value: `${left} kcal`, hint: 'Al borde: cerrá la cocina' };
  return { light: 'green', value: `${left} kcal`, hint: 'Margen disponible' };
}

/** Movimiento: verde si ya entrenó, ámbar si hizo algo o todavía hay tiempo, rojo de noche sin nada. */
export function moveLight(trained: boolean, km: number, minutes: number, now: Date): LightInfo {
  const kmTxt = km >= 0.05 ? `${km.toFixed(1).replace('.', ',')} km` : minutes >= 1 ? `${Math.round(minutes)} min` : '0 km';
  if (trained) return { light: 'green', value: kmTxt === '0 km' ? '✔' : kmTxt, hint: 'Entrenamiento cumplido' };
  if (km > 0 || minutes > 0) return { light: 'amber', value: kmTxt, hint: 'Insuficiente: ≥1 km o 15 min' };
  return now.getHours() >= MOVE_LATE_H ? { light: 'red', value: '0 km', hint: 'Sin entrenar y se va el día' } : { light: 'amber', value: '0 km', hint: 'Pendiente' };
}

/** Agua: verde con el objetivo, rojo si vas atrasado según la hora, ámbar en camino. */
export function waterLight(ml: number, goalMl: number, now: Date): LightInfo {
  const h = hydration(ml, goalMl, now);
  const value = `${(ml / 1000).toFixed(1).replace('.', ',')}/${(goalMl / 1000).toFixed(1).replace('.', ',')} L`;
  if (h.status === 'done') return { light: 'green', value, hint: 'Objetivo cumplido' };
  if (h.status === 'behind') return { light: 'red', value, hint: `Atrasado ${h.deficit} ml` };
  return { light: 'amber', value, hint: 'En camino' };
}

/** Peor luz del conjunto: así se resume el día. */
export const worstLight = (ls: readonly Light[]): Light => (ls.includes('red') ? 'red' : ls.includes('amber') ? 'amber' : 'green');
