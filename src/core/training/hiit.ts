import { MOVES, type MoveId } from './moves';
import { PREP_S } from './routines';
import { buildTimeline, doneUntil, type Step } from './timeline';

export type HiitMove = 'mix' | 'work' | 'burpees' | 'jacks' | 'climbers' | 'knees' | 'squats';
export const HIIT_MOVES: readonly HiitMove[] = ['mix', 'work', 'burpees', 'jacks', 'climbers', 'knees', 'squats'];
/** Mixto: rota estos movimientos en cada intervalo. */
export const MIX: readonly MoveId[] = ['jacks', 'climbers', 'squats', 'burpees', 'knees', 'skaters'];

export const hiitMoveLabel = (m: HiitMove) => (m === 'mix' ? 'Mixto' : m === 'work' ? 'Libre' : MOVES[m].label);

export interface HiitCfg {
  workS: number;
  restS: number;
  rounds: number;
  sets: number;
  /** pausa larga entre series */
  setRestS: number;
  move: HiitMove;
}

export const HIIT_LIMITS = {
  workS: { min: 10, max: 180, step: 5 },
  restS: { min: 0, max: 180, step: 5 },
  rounds: { min: 1, max: 30, step: 1 },
  sets: { min: 1, max: 6, step: 1 },
  setRestS: { min: 0, max: 300, step: 15 },
} as const;

export type HiitField = keyof typeof HIIT_LIMITS;

export const HIIT_PRESETS: readonly { id: string; label: string; cfg: HiitCfg }[] = [
  { id: 'tabata', label: 'Tabata', cfg: { workS: 20, restS: 10, rounds: 8, sets: 1, setRestS: 60, move: 'mix' } },
  { id: 'tabata3', label: 'Tabata ×3', cfg: { workS: 20, restS: 10, rounds: 8, sets: 3, setRestS: 60, move: 'mix' } },
  { id: '30-30', label: '30/30', cfg: { workS: 30, restS: 30, rounds: 10, sets: 1, setRestS: 60, move: 'mix' } },
  { id: '40-20', label: '40/20', cfg: { workS: 40, restS: 20, rounds: 8, sets: 2, setRestS: 60, move: 'mix' } },
];

export const DEFAULT_HIIT: HiitCfg = HIIT_PRESETS[0]!.cfg;

const inRange = (f: HiitField, v: unknown): v is number => typeof v === 'number' && Number.isInteger(v) && v >= HIIT_LIMITS[f].min && v <= HIIT_LIMITS[f].max;

export function isHiitCfg(v: unknown): v is HiitCfg {
  const c = v as Partial<HiitCfg> | null;
  return !!c && (Object.keys(HIIT_LIMITS) as HiitField[]).every((f) => inRange(f, c[f])) && HIIT_MOVES.includes(c.move as HiitMove);
}

/** Ajusta un campo con su paso y sus topes. */
export function bump(cfg: HiitCfg, f: HiitField, dir: 1 | -1): HiitCfg {
  const L = HIIT_LIMITS[f];
  return { ...cfg, [f]: Math.max(L.min, Math.min(L.max, cfg[f] + dir * L.step)) };
}

/** Intervalos: prep, y por serie `rounds` × (trabajo + pausa); sin pausa tras el último trabajo de la serie. */
export function hiitSteps(c: HiitCfg): Step[] {
  const out: Step[] = [{ kind: 'prep', s: PREP_S }];
  let k = 0;
  for (let st = 0; st < c.sets; st++) {
    for (let r = 0; r < c.rounds; r++) {
      const move: MoveId = c.move === 'mix' ? MIX[k % MIX.length]! : c.move;
      k++;
      out.push({ kind: 'work', s: c.workS, move, tag: `${c.sets > 1 ? `Serie ${st + 1}/${c.sets} · ` : ''}Ronda ${r + 1}/${c.rounds}` });
      const lastRound = r === c.rounds - 1;
      if (!lastRound && c.restS > 0) out.push({ kind: 'rest', s: c.restS });
      if (lastRound && st < c.sets - 1 && c.setRestS > 0) out.push({ kind: 'rest', s: c.setRestS, tag: 'Pausa entre series' });
    }
  }
  return out;
}

export function hiitSummary(c: HiitCfg, kg: number): { totalS: number; workS: number; kcal: number } {
  const tl = buildTimeline(hiitSteps(c));
  const d = doneUntil(tl, tl.totalMs, kg);
  return { totalS: d.totalS, workS: d.workS, kcal: d.kcal };
}

export const hiitLabel = (c: HiitCfg) => {
  const preset = HIIT_PRESETS.find((p) => p.cfg.workS === c.workS && p.cfg.restS === c.restS && p.cfg.rounds === c.rounds && p.cfg.sets === c.sets);
  return preset ? preset.label : `HIIT ${c.workS}/${c.restS} ×${c.rounds}${c.sets > 1 ? `×${c.sets}` : ''}`;
};
