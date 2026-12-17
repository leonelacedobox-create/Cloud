/** Agua objetivo: 35 ml por kg de peso corporal, redondeado a 250 ml. */
export const waterGoalMl = (kg: number) => Math.round((kg * 35) / 250) * 250;
export const SLEEP_MIN_H = 7;

export interface ChecklistInput {
  waterMl: number;
  waterGoalMl: number;
  trained: boolean;
  deficitOk: boolean;
  sleepH: number | null;
}

export interface ChecklistItem {
  id: 'water' | 'train' | 'deficit' | 'sleep';
  label: string;
  done: boolean;
  detail: string;
}

export function checklist(i: ChecklistInput): ChecklistItem[] {
  return [
    { id: 'water', label: 'Agua', done: i.waterMl >= i.waterGoalMl, detail: `${(i.waterMl / 1000).toFixed(2)} / ${(i.waterGoalMl / 1000).toFixed(2)} L` },
    { id: 'train', label: 'Entrenamiento', done: i.trained, detail: i.trained ? 'Hecho' : '1 km · 100 reps · 10 min rutina · 10k pasos' },
    { id: 'deficit', label: 'Déficit cumplido', done: i.deficitOk, detail: i.deficitOk ? 'Dentro del límite' : 'Sin cumplir' },
    { id: 'sleep', label: 'Sueño', done: (i.sleepH ?? 0) >= SLEEP_MIN_H, detail: i.sleepH === null ? 'Sin cargar' : `${Math.floor(i.sleepH)}:${String(Math.round((i.sleepH % 1) * 60)).padStart(2, '0')} h` },
  ];
}
