import { MOVES } from './moves';
import { countdownBeat, type Position, type Step } from './timeline';
import { int } from '@/core/format/number';

export type Beep = 'go' | 'rest' | 'tick' | 'done';

export interface Cue {
  speak?: string;
  beep?: Beep;
}

export const stepTitle = (s: Step | null): string => (s?.kind === 'work' && s.move ? MOVES[s.move].label : s?.kind === 'rest' ? 'Pausa' : s?.kind === 'prep' ? 'Preparate' : 'Fin');

/** Qué decir y qué sonar al pasar de `prev` a `cur` (null = primer cuadro de la rutina). */
export function cueFor(prev: Position | null, cur: Position): Cue {
  if (cur.finished) return prev && !prev.finished ? { beep: 'done', speak: 'Rutina terminada.' } : {};
  if (!cur.step) return {};
  if (!prev || prev.index !== cur.index) {
    const s = cur.step;
    if (s.kind === 'prep') return { speak: `Preparate. Primero: ${cur.next ? stepTitle(cur.next) : 'a fondo'}.` };
    if (s.kind === 'rest') return { beep: 'rest', speak: cur.next ? `Pausa. Sigue: ${stepTitle(cur.next)}.` : 'Pausa.' };
    return { beep: 'go', speak: `${stepTitle(s)}. ${int(s.s)} segundos.` };
  }
  return countdownBeat(prev.leftMs, cur.leftMs) ? { beep: 'tick' } : {};
}
