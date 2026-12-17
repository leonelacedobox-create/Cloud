export type Sex = 'm' | 'f';
export type Activity = 'sedentario' | 'ligero' | 'fisico';

export interface Bio {
  sex: Sex;
  birthYear: number;
  heightCm: number;
  activity: Activity;
}

/** Factor de actividad SIN contar el entrenamiento (las carreras se suman aparte). */
export const ACTIVITY_FACTOR: Record<Activity, number> = { sedentario: 1.2, ligero: 1.375, fisico: 1.55 };
export const ACTIVITY_LABEL: Record<Activity, string> = {
  sedentario: 'Sedentario (oficina)',
  ligero: 'Ligero (de pie / caminando)',
  fisico: 'Físico (trabajo pesado)',
};

/** Piso calórico: por debajo se come músculo y se rompe la adherencia. */
export const KCAL_FLOOR: Record<Sex, number> = { m: 1500, f: 1200 };

export function bmi(kg: number, heightCm: number): number {
  const m = heightCm / 100;
  return kg / (m * m);
}

export function bmiCategory(v: number): { label: string; tone: 'ok' | 'active' | 'alert' } {
  if (v < 18.5) return { label: 'Bajo peso', tone: 'alert' };
  if (v < 25) return { label: 'Normal', tone: 'ok' };
  if (v < 30) return { label: 'Sobrepeso', tone: 'active' };
  if (v < 35) return { label: 'Obesidad I', tone: 'alert' };
  if (v < 40) return { label: 'Obesidad II', tone: 'alert' };
  return { label: 'Obesidad III', tone: 'alert' };
}

export const ageFrom = (birthYear: number, now: Date = new Date()) => now.getFullYear() - birthYear;

/** Mifflin-St Jeor. */
export function bmr(kg: number, heightCm: number, age: number, sex: Sex): number {
  return 10 * kg + 6.25 * heightCm - 5 * age + (sex === 'm' ? 5 : -161);
}

export interface Budget {
  bmi: number;
  bmr: number;
  tdee: number;
  /** límite diario estricto de ingesta */
  dailyLimit: number;
  /** kcal diarias que el piso impide recortar: hay que quemarlas entrenando */
  exerciseShortfall: number;
  floor: number;
}

export function dailyBudget(kg: number, bio: Bio, dailyDeficit: number, now: Date = new Date()): Budget {
  const b = bmr(kg, bio.heightCm, ageFrom(bio.birthYear, now), bio.sex);
  const tdee = b * ACTIVITY_FACTOR[bio.activity];
  const floor = KCAL_FLOOR[bio.sex];
  const deficit = Number.isFinite(dailyDeficit) ? dailyDeficit : tdee;
  const raw = tdee - deficit;
  const dailyLimit = Math.max(floor, raw);
  return { bmi: bmi(kg, bio.heightCm), bmr: b, tdee, dailyLimit, exerciseShortfall: Math.max(0, floor - raw), floor };
}

export function isBio(v: unknown): v is Bio {
  const b = v as Partial<Bio> | null;
  return (
    !!b &&
    (b.sex === 'm' || b.sex === 'f') &&
    typeof b.birthYear === 'number' &&
    b.birthYear > 1900 &&
    typeof b.heightCm === 'number' &&
    b.heightCm >= 120 &&
    b.heightCm <= 230 &&
    (b.activity === 'sedentario' || b.activity === 'ligero' || b.activity === 'fisico')
  );
}
