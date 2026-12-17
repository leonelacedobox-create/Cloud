export interface DayBudget {
  limit: number; // límite estricto de ingesta
  burned: number; // kcal de entrenamiento del día
  eaten: number;
  available: number; // limit + burned
  remaining: number; // available − eaten (negativo = excedido)
  over: boolean;
}

/** Presupuesto del día: se descuenta al comer y se amplía al entrenar. */
export function dayBudget(limit: number, eaten: number, burned: number): DayBudget {
  const available = limit + burned;
  const remaining = available - eaten;
  return { limit, burned, eaten, available, remaining, over: remaining < 0 };
}
