import { dec } from '@/core/format/number';
/** Modo Sin piedad: el HUD sólo con números crudos y órdenes de una línea. */
export interface NoMercyFacts {
  weighDue: boolean;
  weighedToday: boolean;
  /** kcal que quedan (negativo = te pasaste); null sin biometría */
  kcalLeft: number | null;
  foodLogged: boolean;
  /** km para pagar el exceso de hoy */
  overKm: number;
  trained: boolean;
  /** km obligatorios hoy (deuda pendiente o mínimo) */
  runKm: number;
  waterLeftMl: number;
  debtKm: number;
  /** kg sobre la curva (0 si no está en zona roja) */
  redKg: number;
}


/** Órdenes en orden de urgencia. Vacío = día cumplido. */
export function noMercyOrders(f: NoMercyFacts): string[] {
  const out: string[] = [];
  if (f.weighDue && !f.weighedToday) out.push('Pesate. Ahora.');
  if (f.kcalLeft !== null && f.kcalLeft < 0) out.push(`Pagá ${dec(f.overKm)} km. Te pasaste ${-f.kcalLeft} kcal.`);
  else if (!f.foodLogged) out.push('Registrá cada bocado.');
  else if (f.kcalLeft !== null) out.push(`Máximo ${f.kcalLeft} kcal más. Ni una.`);
  if (!f.trained) out.push(`Corré ${dec(f.runKm)} km.`);
  if (f.waterLeftMl > 0) out.push(`Tomá ${dec(f.waterLeftMl / 1000)} L.`);
  if (f.debtKm > 0) out.push(`Deuda: ${dec(f.debtKm)} km. Pagala.`);
  if (f.redKg > 0) out.push(`Zona roja: +${dec(f.redKg)} kg. Sin margen.`);
  return out;
}

/** km obligatorios del día: lo que se debe, con un piso de 3 km. */
export const mandatoryKm = (debtKm: number) => Math.max(3, Math.round(debtKm * 10) / 10);
