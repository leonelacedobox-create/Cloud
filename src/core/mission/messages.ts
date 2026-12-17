import type { Severity } from './deficit';
import { dec } from '@/core/format/number';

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

export const BEHIND = [
  'Vas atrasado {kg} kg respecto al ritmo ideal. Salí a quemarlo.',
  '{kg} kg por encima de la curva. Son ~{km} km de carrera. Movete.',
  'Atraso de {kg} kg. El plan no se negocia. Recuperalo hoy.',
] as const;
export const AHEAD = [
  'Vas {kg} kg adelante del ritmo. No aflojes ahora.',
  '{kg} kg bajo la curva ideal. Bien. Mañana igual o mejor.',
  'Ventaja de {kg} kg. La ventaja se pierde en un fin de semana. Seguí.',
] as const;
export const ON = [
  'En línea con el plan. Mantené el ritmo exacto.',
  'Clavado en la curva. Cero desvío. Repetí mañana.',
] as const;

/** Bancos de frases que reemplazan a los del sistema (frases propias del operador). */
export interface MessageBank {
  behind: readonly string[];
  ahead: readonly string[];
  on: readonly string[];
}
const SYSTEM_BANK: MessageBank = { behind: BEHIND, ahead: AHEAD, on: ON };

export function missionMessage(i: MessageInput, bank: MessageBank = SYSTEM_BANK): SystemMessage {
  const fill = (t: string, kg: number) =>
    t.replaceAll('{kg}', dec(Math.abs(kg))).replaceAll('{km}', dec(kmToBurn(Math.abs(kg), i.currentKg), 0));

  if (i.accomplished)
    return { tone: 'ok', code: 'DONE', text: 'Objetivo alcanzado. No te relajes: mantené o fijá una meta nueva.' };
  if (i.expired)
    return {
      tone: 'alert',
      code: 'EXPIRED',
      text: `Misión vencida. Te faltaron ${dec(i.remainingKg)} kg. Redefiní la fecha y dejá de fallar.`,
    };
  if (i.weighedToday === false)
    return { tone: 'alert', code: 'NO_WEIGH', text: 'Sin pesaje hoy. Subite a la balanza. Lo que no se mide, no baja.' };
  if (i.deviationKg > ON_TRACK_KG) return { tone: 'alert', code: 'BEHIND', text: fill(pick(bank.behind, i.daySeed), i.deviationKg) };
  if (i.severity === 'irreal')
    return { tone: 'alert', code: 'UNREAL', text: 'Plan irreal para el tiempo que queda. Corregí la fecha o aceptá el castigo.' };
  if (i.deviationKg < -ON_TRACK_KG) return { tone: 'ok', code: 'AHEAD', text: fill(pick(bank.ahead, i.daySeed), i.deviationKg) };
  return { tone: 'active', code: 'ON_TRACK', text: fill(pick(bank.on, i.daySeed), i.deviationKg) };
}
