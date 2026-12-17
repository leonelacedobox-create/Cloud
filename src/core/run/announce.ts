import type { Split } from './splits';

/** "5 minutos 40" — formato que los TTS leen bien. */
export function spokenPace(secPerKm: number): string {
  const s = Math.round(secPerKm);
  const m = Math.floor(s / 60);
  const r = s % 60;
  return r === 0 ? `${m} minutos` : `${m} minutos ${r}`;
}

/** Texto del aviso de kilómetro. */
export function kmAnnouncement(split: Split, avgPaceS: number | null): string {
  const pace = spokenPace(split.durationMs / 1000);
  const base = `Kilómetro ${split.km}. Ritmo: ${pace}.`;
  if (avgPaceS === null) return base;
  const diff = split.durationMs / 1000 - avgPaceS;
  if (diff > 15) return `${base} Estás aflojando. Apretá.`;
  if (diff < -15) return `${base} Más rápido que tu promedio. Sostenelo.`;
  return base;
}

/** Aviso de vuelta: «Vuelta 3. 1 minuto 45. Ritmo: 4 minutos 10.» */
export function lapAnnouncement(n: number, ms: number, paceS: number | null): string {
  const secs = Math.round(ms / 1000);
  const m = Math.floor(secs / 60);
  const r = secs % 60;
  const t = m === 0 ? `${r} segundos` : r === 0 ? `${m} ${m === 1 ? 'minuto' : 'minutos'}` : `${m} ${m === 1 ? 'minuto' : 'minutos'} ${r}`;
  return `Vuelta ${n}. ${t}.${paceS !== null ? ` Ritmo: ${spokenPace(paceS)}.` : ''}`;
}
