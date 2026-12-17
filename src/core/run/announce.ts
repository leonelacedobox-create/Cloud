import { fillPhrase, pickPhrase } from '@/core/phrases/phrases';
import type { Split } from './splits';

/** Km más lento que el promedio ({seg} = segundos de más). */
export const SLOW = ['Estás aflojando. Apretá.', '{seg} segundos más lento que tu promedio. Despertate.', 'Bajaste el ritmo. El cansancio no es excusa.'];
/** Km más rápido que el promedio ({seg} = segundos de menos). */
export const FAST = ['Más rápido que tu promedio. Sostenelo.', '{seg} segundos más rápido. Así se corre.', 'Ritmo arriba del promedio. No lo regales.'];
/** Meta de la carrera liquidada. */
export const GOAL_DONE = ['Meta liquidada. Si te queda aire, seguí.', 'Meta cumplida. Esto es disciplina.', 'Objetivo destruido. Lo que sigue es extra.'];

/** Diferencia (s) a partir de la que el km se comenta. */
export const PACE_DIFF_S = 15;

/** "5 minutos 40" — formato que los TTS leen bien. */
export function spokenPace(secPerKm: number): string {
  const s = Math.round(secPerKm);
  const m = Math.floor(s / 60);
  const r = s % 60;
  return r === 0 ? `${m} minutos` : `${m} minutos ${r}`;
}

/** Texto del aviso de kilómetro. Las frases rotan por km (las propias del operador entran por `pools`). */
export function kmAnnouncement(split: Split, avgPaceS: number | null, pools: { slow: readonly string[]; fast: readonly string[] } = { slow: SLOW, fast: FAST }): string {
  const pace = spokenPace(split.durationMs / 1000);
  const base = `Kilómetro ${split.km}. Ritmo: ${pace}.`;
  if (avgPaceS === null) return base;
  const diff = split.durationMs / 1000 - avgPaceS;
  const pool = diff > PACE_DIFF_S ? pools.slow : diff < -PACE_DIFF_S ? pools.fast : null;
  if (!pool?.length) return base;
  return `${base} ${fillPhrase(pickPhrase(pool, split.km - 2), { seg: String(Math.round(Math.abs(diff))) })}`;
}

/** Aviso de vuelta: «Vuelta 3. 1 minuto 45. Ritmo: 4 minutos 10.» */
export function lapAnnouncement(n: number, ms: number, paceS: number | null): string {
  const secs = Math.round(ms / 1000);
  const m = Math.floor(secs / 60);
  const r = secs % 60;
  const t = m === 0 ? `${r} segundos` : r === 0 ? `${m} ${m === 1 ? 'minuto' : 'minutos'}` : `${m} ${m === 1 ? 'minuto' : 'minutos'} ${r}`;
  return `Vuelta ${n}. ${t}.${paceS !== null ? ` Ritmo: ${spokenPace(paceS)}.` : ''}`;
}
