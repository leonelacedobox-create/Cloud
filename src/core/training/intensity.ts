import { fmtSleepH } from '@/core/body/sleep';
import { SETS_RANGE, type SetPlan } from '@/core/strength/sets';
import type { LoadLevel } from './load';

/** Intensidad del día: ajusta el volumen del plan y las series. Suave no es descanso: se entrena igual. */
export type Intensity = 'soft' | 'standard' | 'assault';
export const INTENSITIES: readonly Intensity[] = ['soft', 'standard', 'assault'];
export const isIntensity = (v: unknown): v is Intensity => v === 'soft' || v === 'standard' || v === 'assault';

export const INTENSITY: Record<Intensity, { label: string; factor: number; setDelta: number; desc: string }> = {
  soft: { label: 'Suave', factor: 0.7, setDelta: -1, desc: 'Volumen al 70 % y una serie menos. Se entrena igual: se recupera más.' },
  standard: { label: 'Estándar', factor: 1, setDelta: 0, desc: 'Lo planificado. Ni más ni menos.' },
  assault: { label: 'Asalto', factor: 1.25, setDelta: 1, desc: 'Volumen al 125 % y una serie más. Sólo si venís descansado.' },
};

const half = (v: number) => Math.round(v * 2) / 2;
/** Km del plan con la intensidad del día (mínimo 1 km). */
export const scaleKm = (km: number, i: Intensity) => Math.max(1, half(km * INTENSITY[i].factor));

/** Series del plan de fuerza con la intensidad del día (las reps no cambian). */
export function intensityPlan(plan: SetPlan, i: Intensity): SetPlan {
  const d = INTENSITY[i].setDelta;
  if (!d) return plan;
  const out = { ...plan };
  for (const k of Object.keys(out) as (keyof SetPlan)[]) out[k] = { ...out[k], sets: Math.max(SETS_RANGE.min, Math.min(SETS_RANGE.max, out[k].sets + d)) };
  return out;
}

/** Qué conviene hoy según la carga y el sueño. */
export function suggestIntensity(o: { level: LoadLevel; noRest: boolean; sleepH: number | null; pain?: { level: number; name: string } | null }): { i: Intensity; why: string } {
  if (o.pain && o.pain.level >= 4) return { i: 'soft', why: `${o.pain.name} ${o.pain.level}/10: hoy suave y sin impacto ahí.` };
  if (o.level === 'overload') return { i: 'soft', why: 'Sobrecarga: la carga del mes pide bajar hoy.' };
  if (o.noRest) return { i: 'soft', why: '7 días sin bajar: hoy suave o te rompés.' };
  if (o.sleepH !== null && o.sleepH < 6) return { i: 'soft', why: `Dormiste ${fmtSleepH(o.sleepH)} h: hoy suave, mañana se recupera.` };
  if (o.level === 'low') return { i: 'assault', why: 'Venís aflojando: hoy se recupera terreno.' };
  if (o.level === 'caution') return { i: 'standard', why: 'Carga alta: lo planificado, sin extras.' };
  return { i: 'standard', why: 'Carga en zona: lo planificado.' };
}

/** Aviso si la elección va contra lo que dicen los datos. */
export function intensityWarning(i: Intensity, o: { level: LoadLevel; noRest: boolean; sleepH: number | null; pain?: { level: number; name: string } | null }): string | null {
  if (i !== 'assault') return null;
  if (o.pain && o.pain.level >= 4) return `Asalto con ${o.pain.name.toLowerCase()} en ${o.pain.level}/10: así se convierte en lesión.`;
  if (o.level === 'overload') return 'Asalto en sobrecarga: así llegan las lesiones. Lo elegiste vos.';
  if (o.noRest) return 'Asalto tras 7 días sin bajar: riesgo alto.';
  if (o.sleepH !== null && o.sleepH < 6) return 'Asalto con menos de 6 h de sueño: el cuerpo no rinde lo que pedís.';
  return null;
}
