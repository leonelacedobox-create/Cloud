import type { Severity } from './deficit';

export type Tone = 'ok' | 'active' | 'alert';
export interface SystemMessage {
  tone: Tone;
  code: string;
  text: string;
}

export interface MessageInput {
  accomplished: boolean;
  expired: boolean;
  severity: Severity;
  deviationKg: number; // + atrasado / − adelantado
  remainingKg: number;
  currentKg: number;
  weighedToday: boolean | null; // null = no aplica todavía
  daySeed: number; // rota variantes de texto por día
}

/** Tolerancia: ±100 g se considera "en línea". */
export const ON_TRACK_KG = 0.1;

/** km de carrera que queman `kg` de grasa para un cuerpo de `bodyKg`. */
export const kmToBurn = (kg: number, bodyKg: number) => (kg * 7700) / (bodyKg * 1.036);

const pick = (arr: readonly string[], seed: number) => arr[Math.abs(seed) % arr.length]!;

const BEHIND = [
  'Vas atrasado {kg} kg respecto al ritmo ideal. Salí a quemarlo.',
  '{kg} kg por encima de la curva. Son ~{km} km de carrera. Movete.',
  'Atraso de {kg} kg. El plan no se negocia. Recuperalo hoy.',
] as const;
const AHEAD = [
  'Vas {kg} kg adelante del ritmo. No aflojes ahora.',
  '{kg} kg bajo la curva ideal. Bien. Mañana igual o mejor.',
  'Ventaja de {kg} kg. La ventaja se pierde en un fin de semana. Seguí.',
] as const;
const ON = [
  'En línea con el plan. Mantené el ritmo exacto.',
  'Clavado en la curva. Cero desvío. Repetí mañana.',
] as const;

export function missionMessage(i: MessageInput): SystemMessage {
  const fill = (t: string, kg: number) =>
    t.replace('{kg}', Math.abs(kg).toFixed(1)).replace('{km}', kmToBurn(Math.abs(kg), i.currentKg).toFixed(0));

  if (i.accomplished)
    return { tone: 'ok', code: 'DONE', text: 'Objetivo alcanzado. No te relajes: mantené o fijá una meta nueva.' };
  if (i.expired)
    return {
      tone: 'alert',
      code: 'EXPIRED',
      text: `Misión vencida. Te faltaron ${i.remainingKg.toFixed(1)} kg. Redefiní la fecha y dejá de fallar.`,
    };
  if (i.weighedToday === false)
    return { tone: 'alert', code: 'NO_WEIGH', text: 'Sin pesaje hoy. Subite a la balanza. Lo que no se mide, no baja.' };
  if (i.deviationKg > ON_TRACK_KG) return { tone: 'alert', code: 'BEHIND', text: fill(pick(BEHIND, i.daySeed), i.deviationKg) };
  if (i.severity === 'irreal')
    return { tone: 'alert', code: 'UNREAL', text: 'Plan irreal para el tiempo que queda. Corregí la fecha o aceptá el castigo.' };
  if (i.deviationKg < -ON_TRACK_KG) return { tone: 'ok', code: 'AHEAD', text: fill(pick(AHEAD, i.daySeed), i.deviationKg) };
  return { tone: 'active', code: 'ON_TRACK', text: pick(ON, i.daySeed) };
}
