import { describe, expect, it } from 'vitest';
import { COOLDOWN, minutesSince, WARM_VALID_MIN, WARMUPS } from './warmup';
import { activeRestCredit, MOBILITY_STEPS, restKcal, restQuota } from './activeRest';
import { bump, HIIT_PRESETS, hiitLabel, hiitSteps, hiitSummary, isHiitCfg, type HiitCfg } from './hiit';
import { evaluateDay, type DayFacts } from '@/core/discipline/verdict';
import { cueFor } from './cues';
import { ROUTINES, circuit, PREP_S } from './routines';
import { buildTimeline, countdownBeat, doneUntil, positionAt } from './timeline';
import { parseWorkout, workoutDay, type Workout } from './workout';

describe('línea de tiempo de rutina', () => {
  const tl = buildTimeline(circuit(['jacks', 'burpees'], 40, 20));
  it('arma prep + trabajo/pausa sin pausa al final', () => {
    expect(tl.steps.map((s) => s.kind)).toEqual(['prep', 'work', 'rest', 'work']);
    expect(tl.totalMs).toBe((PREP_S + 40 + 20 + 40) * 1000);
  });
  it('ubica el paso por tiempo absoluto', () => {
    expect(positionAt(tl, 0).step?.kind).toBe('prep');
    const p = positionAt(tl, (PREP_S + 5) * 1000);
    expect(p.step?.move).toBe('jacks');
    expect(p.leftMs).toBe(35_000);
    expect(p.next?.move).toBe('burpees');
    expect(positionAt(tl, tl.totalMs).finished).toBe(true);
  });
  it('cuenta trabajo y kcal hasta donde llegó', () => {
    const half = doneUntil(tl, (PREP_S + 20) * 1000, 90);
    expect(half.workS).toBe(20);
    expect(half.kcal).toBeCloseTo((8 * 90 * 20) / 3600, 1);
    const all = doneUntil(tl, tl.totalMs + 99_000, 90);
    expect(all.totalS).toBe(PREP_S + 100);
    expect(all.workS).toBe(80);
    // tijeras 8 MET, burpees 10, pausa 2
    expect(all.kcal).toBeCloseTo((8 * 90 * 40 + 10 * 90 * 40 + 2 * 90 * 20) / 3600, 1);
  });
  it('pita en 3, 2 y 1', () => {
    expect(countdownBeat(3200, 2900)).toBe(3);
    expect(countdownBeat(2900, 2700)).toBeNull();
    expect(countdownBeat(1100, 900)).toBe(1);
  });
});

describe('rutinas express', () => {
  it('duran 10 y 15 minutos', () => {
    expect(Math.round(buildTimeline(ROUTINES.express10.steps).totalMs / 60_000)).toBe(10);
    expect(Math.round(buildTimeline(ROUTINES.express15.steps).totalMs / 60_000)).toBe(15);
  });
});

describe('voz de la rutina', () => {
  const tl = buildTimeline(circuit(['squats', 'pushups'], 30, 15));
  it('anuncia el primer ejercicio en la preparación, cada paso y el final', () => {
    expect(cueFor(null, positionAt(tl, 0)).speak).toBe('Preparate. Primero: Sentadillas.');
    const go = cueFor(positionAt(tl, 9_900), positionAt(tl, 10_100));
    expect(go).toEqual({ beep: 'go', speak: 'Sentadillas. 30 segundos.' });
    expect(cueFor(positionAt(tl, 39_900), positionAt(tl, 40_100)).speak).toBe('Pausa. Sigue: Flexiones.');
    expect(cueFor(positionAt(tl, 36_900), positionAt(tl, 37_100))).toEqual({ beep: 'tick' });
    expect(cueFor(positionAt(tl, tl.totalMs - 100), positionAt(tl, tl.totalMs)).speak).toBe('Rutina terminada.');
  });
});

describe('registro de sesiones', () => {
  const w = (o: Partial<Workout>): Workout => ({ id: 'x', date: '2026-12-17', ts: 1, kind: 'express', label: 'Quema 10', totalS: 600, workS: 400, kcal: 90, ...o });
  it('valida lo leído', () => {
    expect(parseWorkout(w({}))).toEqual(w({}));
    expect(parseWorkout(w({ workS: 700 }))).toBeNull();
    expect(parseWorkout({ ...w({}), kind: 'yoga' })).toBeNull();
  });
  it('calentar y enfriar suman kcal pero no cuentan como entrenamiento', () => {
    const d = workoutDay([w({}), w({ id: 'y', kind: 'warmup', totalS: 240, kcal: 15 })], '2026-12-17');
    expect(d.trainMin).toBe(10);
    expect(d.allMin).toBe(14);
    expect(d.kcal).toBe(105);
  });
  it('10 min de rutina salvan el día sin carrera', () => {
    const f: DayFacts = { day: '2026-12-17', eaten: 1500, foodEntries: 3, limit: 1800, burned: 90, kmRun: 0, minutesTrained: 0, strengthSessions: 0, stepsChecked: false, bodyKg: 90 };
    expect(evaluateDay(f).reasons).toContain('noTrain');
    expect(evaluateDay({ ...f, workoutMin: 9.9 }).trained).toBe(false);
    expect(evaluateDay({ ...f, workoutMin: 10 }).status).toBe('ok');
  });
});

describe('Quema 10 alcanza justo el mínimo', () => {
  it('completa son 10 min: cuenta como día entrenado', () => {
    expect(buildTimeline(ROUTINES.express10.steps).totalMs).toBe(600_000);
  });
});

describe('HIIT', () => {
  it('Tabata: 8 × 20/10 = 4 min (sin pausa tras el último) + prep', () => {
    const c = HIIT_PRESETS[0]!.cfg;
    const steps = hiitSteps(c);
    expect(steps.filter((s) => s.kind === 'work')).toHaveLength(8);
    expect(hiitSummary(c, 80).totalS).toBe(PREP_S + 8 * 20 + 7 * 10);
    expect(steps[1]?.tag).toBe('Ronda 1/8');
  });
  it('series con pausa larga entre ellas y mixto rotando movimientos', () => {
    const c: HiitCfg = { workS: 40, restS: 20, rounds: 3, sets: 2, setRestS: 60, move: 'mix' };
    const steps = hiitSteps(c);
    expect(steps.filter((s) => s.tag === 'Pausa entre series')).toHaveLength(1);
    expect(steps.filter((s) => s.kind === 'work').map((s) => s.move)).toEqual(['jacks', 'climbers', 'squats', 'burpees', 'knees', 'skaters']);
    expect(steps.find((s) => s.kind === 'work' && s.tag?.startsWith('Serie 2/2'))).toBeTruthy();
    expect(hiitSummary(c, 80).totalS).toBe(PREP_S + 6 * 40 + 4 * 20 + 60);
  });
  it('respeta topes y valida lo guardado', () => {
    let c = HIIT_PRESETS[0]!.cfg;
    for (let i = 0; i < 10; i++) c = bump(c, 'workS', -1);
    expect(c.workS).toBe(10);
    expect(bump({ ...c, sets: 6 }, 'sets', 1).sets).toBe(6);
    expect(isHiitCfg(c)).toBe(true);
    expect(isHiitCfg({ ...c, rounds: 0 })).toBe(false);
    expect(isHiitCfg({ ...c, move: 'yoga' })).toBe(false);
    expect(hiitLabel(c)).toBe('HIIT 10/10 ×8');
    expect(hiitLabel(HIIT_PRESETS[2]!.cfg)).toBe('30/30');
  });
});

describe('descanso activo', () => {
  const rest = (date: string, min: number, ts = 1): Workout => ({ id: `${date}${min}${ts}`, date, ts, kind: 'activeRest', label: 'Caminata', totalS: min * 60, workS: min * 60, kcal: 50 });
  it('salva un solo día por semana (lunes a domingo), el primero con ≥ 20 min', () => {
    // 2026-12-14 es lunes
    const l = [rest('2026-12-15', 15), rest('2026-12-16', 30), rest('2026-12-18', 40)];
    expect(activeRestCredit(l, '2026-12-15')).toBe(false); // 15 min no alcanza
    expect(activeRestCredit(l, '2026-12-16')).toBe(true);
    expect(activeRestCredit(l, '2026-12-18')).toBe(false); // cupo usado
    expect(restQuota(l, '2026-12-20')).toEqual({ used: 1, left: 0, creditedDay: '2026-12-16' });
    // la semana siguiente vuelve el cupo
    expect(activeRestCredit([...l, rest('2026-12-21', 20)], '2026-12-21')).toBe(true);
  });
  it('no cuenta como minutos de rutina (no se puede apilar)', () => {
    expect(workoutDay([rest('2026-12-16', 60)], '2026-12-16').trainMin).toBe(0);
  });
  it('el veredicto lo toma como entrenado', () => {
    const f: DayFacts = { day: '2026-12-16', eaten: 1500, foodEntries: 3, limit: 1800, burned: 90, kmRun: 0, minutesTrained: 0, strengthSessions: 0, stepsChecked: false, bodyKg: 90 };
    expect(evaluateDay({ ...f, activeRest: true }).trained).toBe(true);
  });
  it('la movilidad guiada dura 20 min y cuenta', () => {
    expect(buildTimeline(MOBILITY_STEPS).totalMs).toBe(1_210_000);
    expect(restKcal('walk', 30, 90)).toBeCloseTo(157.5, 1);
  });
});

describe('calentar y enfriar', () => {
  it('duran 3, 5 y 5 minutos, sin pausas', () => {
    expect(buildTimeline(WARMUPS.short.steps).totalMs).toBe(180_000);
    expect(buildTimeline(WARMUPS.full.steps).totalMs).toBe(300_000);
    expect(buildTimeline(COOLDOWN.steps).totalMs).toBe(300_000);
    expect(WARMUPS.full.steps.some((s) => s.kind === 'rest')).toBe(false);
  });
  it('calentado: vale 30 minutos desde que terminó', () => {
    const w = (ts: number): Workout => ({ id: String(ts), date: '2026-12-18', ts, kind: 'warmup', label: 'Calentar 3′', totalS: 180, workS: 170, kcal: 10 });
    const l = [w(1_000_000), w(2_000_000)];
    expect(minutesSince(l, 'warmup', 2_000_000 + 5 * 60_000, WARM_VALID_MIN)).toBe(5);
    expect(minutesSince(l, 'warmup', 2_000_000 + 31 * 60_000, WARM_VALID_MIN)).toBeNull();
    expect(minutesSince(l, 'cooldown', 2_000_000, WARM_VALID_MIN)).toBeNull();
  });
});
