/** Avisos de cuenta regresiva (m que faltan). */
export const COUNTDOWN_MARKS = [1000, 500, 200, 100] as const;

export interface Countdown {
  remainingM: number;
  /** ms hasta llegar al ritmo dado; null sin ritmo */
  etaMs: number | null;
  done: boolean;
}

export function countdown(goalM: number, distanceM: number, paceS: number | null): Countdown {
  const remainingM = Math.max(0, goalM - distanceM);
  const etaMs = paceS !== null && paceS > 0 && Number.isFinite(paceS) ? Math.round((remainingM / 1000) * paceS * 1000) : null;
  return { remainingM, etaMs, done: remainingM <= 0 };
}

/**
 * Marca cruzada entre dos lecturas (la más chica si se cruzaron varias de golpe). Sólo marcas por debajo de la
 * meta: en una meta de 800 m no se avisa «falta 1 km».
 */
export function crossedMark(prevRem: number, rem: number, goalM: number): number | null {
  let hit: number | null = null;
  for (const m of COUNTDOWN_MARKS) if (m < goalM && prevRem > m && rem <= m) hit = m;
  return hit;
}

export const markPhrase = (m: number) => (m >= 1000 ? `Falta ${m / 1000} kilómetro. No aflojes.` : m <= 100 ? `Últimos ${m} metros. Todo.` : `Faltan ${m} metros.`);

/**
 * La marca cae justo en un km entero: ahí ya habla el aviso por km (y `say` corta lo anterior). Ese aviso suma la
 * frase de la cuenta regresiva en vez de pisarse con ella.
 */
export const onKm = (goalM: number, m: number) => goalM - m > 0 && (goalM - m) % 1000 === 0;

/** Marca que coincide con el km `kmDone` recién cumplido (para sumarla al aviso por km). */
export function kmMark(goalM: number, kmDone: number): number | null {
  const m = goalM - kmDone * 1000;
  return (COUNTDOWN_MARKS as readonly number[]).includes(m) && m < goalM ? m : null;
}
