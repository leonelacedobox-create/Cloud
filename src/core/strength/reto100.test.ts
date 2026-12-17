import { describe, expect, it } from 'vitest';
import { retoDone, retoExpected, retoReps, retoStreak, retoWeek } from './reto100';
import type { StrengthSet } from './strength';

let n = 0;
const s = (date: string, ex: StrengthSet['ex'], amount: number): StrengthSet => ({ id: String(n++), date, ts: n, ex, amount, kcal: 1 });
const full = (date: string) => [s(date, 'pushups', 60), s(date, 'pushups', 40), s(date, 'squats', 100)];

describe('reto 100', () => {
  it('suma las series del día por ejercicio', () => {
    const l = [...full('2026-12-18'), s('2026-12-18', 'situps', 50)];
    expect(retoReps(l, '2026-12-18')).toEqual({ pushups: 100, squats: 100 });
    expect(retoDone(l, '2026-12-18', 'both')).toBe(true);
    expect(retoDone([s('2026-12-18', 'pushups', 100)], '2026-12-18', 'both')).toBe(false);
    expect(retoDone([s('2026-12-18', 'pushups', 100)], '2026-12-18', 'pushups')).toBe(true);
  });
  it('racha: hoy sin terminar no la corta; un día salteado sí', () => {
    const l = [...full('2026-12-14'), ...full('2026-12-16'), ...full('2026-12-17')];
    expect(retoStreak(l, '2026-12-18', 'both', '2026-12-10')).toEqual({ current: 2, best: 2, todayDone: false });
    const l2 = [...l, ...full('2026-12-18')];
    expect(retoStreak(l2, '2026-12-18', 'both', '2026-12-10')).toEqual({ current: 3, best: 3, todayDone: true });
    // antes de activar el reto no cuenta
    expect(retoStreak(l2, '2026-12-18', 'both', '2026-12-17').best).toBe(2);
  });
  it('lo esperado se reparte de 8 a 22', () => {
    expect(retoExpected(new Date('2026-12-18T07:00:00'))).toBe(0);
    expect(retoExpected(new Date('2026-12-18T15:00:00'))).toBe(50);
    expect(retoExpected(new Date('2026-12-18T23:00:00'))).toBe(100);
  });
  it('semana: cumplido, a medias, nada y antes del reto', () => {
    const l = [...full('2026-12-17'), s('2026-12-16', 'squats', 30)];
    const w = retoWeek(l, '2026-12-18', 'both', '2026-12-14');
    expect(w.map((d) => d.status)).toEqual(['off', 'off', 'none', 'none', 'partial', 'done', 'none']);
  });
});
