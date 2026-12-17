/** Relación cintura/altura (WHtR): la cintura tiene que medir menos de la mitad de tu altura. */
export type WhtrBand = 'low' | 'healthy' | 'risk' | 'high';

export const WHTR_TARGET = 0.5;
export const WHTR_HIGH = 0.6;
export const WHTR_LOW = 0.4;

export interface Whtr {
  ratio: number;
  band: WhtrBand;
  /** cm de cintura que sobran para llegar a 0,5 (0 si ya está) */
  toTargetCm: number;
  /** cintura objetivo en cm (mitad de la altura) */
  targetCm: number;
}

export const whtrBand = (r: number): WhtrBand => (r < WHTR_LOW ? 'low' : r < WHTR_TARGET ? 'healthy' : r < WHTR_HIGH ? 'risk' : 'high');

export function whtr(waistCm: number | null, heightCm: number | null | undefined): Whtr | null {
  if (!waistCm || !heightCm || waistCm <= 0 || heightCm < 100) return null;
  const ratio = Math.round((waistCm / heightCm) * 1000) / 1000;
  const targetCm = Math.round(heightCm * WHTR_TARGET * 10) / 10;
  return { ratio, band: whtrBand(ratio), targetCm, toTargetCm: Math.max(0, Math.round((waistCm - targetCm) * 10) / 10) };
}

export const WHTR_TEXT: Record<WhtrBand, { label: string; body: string }> = {
  low: { label: 'Muy bajo', body: 'Debajo de 0,40. No sigas recortando: hablalo con un médico.' },
  healthy: { label: 'Saludable', body: 'Cintura bajo la mitad de tu altura. Objetivo cumplido: sostenelo.' },
  risk: { label: 'Riesgo aumentado', body: 'Grasa abdominal sobre lo sano. Cada cm que baja es riesgo que se va.' },
  high: { label: 'Riesgo alto', body: 'Grasa visceral alta. Esto es salud, no estética: la misión es obligatoria.' },
};

/** Progreso de la relación entre la primera y la última cintura (en puntos de ratio, negativo = mejora). */
export function whtrProgress(firstWaist: number | null, lastWaist: number | null, heightCm: number | null | undefined): number | null {
  const a = whtr(firstWaist, heightCm);
  const b = whtr(lastWaist, heightCm);
  return a && b ? Math.round((b.ratio - a.ratio) * 1000) / 1000 : null;
}
