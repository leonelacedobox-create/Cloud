import { describe, expect, it } from 'vitest';
import { buildWeekPlan, parseWeekPlan, planKm, planStatus, reschedule, type DayDone } from './weekPlan';

const W = '2026-12-14'; // lunes
const none: DayDone = { km: 0, strength: false, hiitMin: 0, activeRest: false };

describe('plan semanal', () => {
  it('arma lunes a domingo con meta +15 % y fondo el domingo', () => {
    const p = buildWeekPlan({ week: '2026-12-17', avgWeeklyKm: 20, runsPerWeek: 3, level: 'ok', now: 0 });
    expect(p.week).toBe(W);
    expect(p.days.map((d) => d.day)).toEqual(['2026-12-14', '2026-12-15', '2026-12-16', '2026-12-17', '2026-12-18', '2026-12-19', '2026-12-20']);
    expect(p.days.map((d) => d.kind)).toEqual(['strength', 'run', 'activeRest', 'run', 'strength', 'hiit', 'long']);
    expect(p.basis.targetKm).toBe(23);
    expect(p.days[6]).toMatchObject({ kind: 'long', km: 8 });
    expect(planKm(p)).toBe(8 + 7.5 * 2);
    expect(p.days.filter((d) => d.kind === 'activeRest')).toHaveLength(1);
  });
  it('sobrecarga: descarga −10 % y un día menos; aflojando: uno más', () => {
    const d = buildWeekPlan({ week: W, avgWeeklyKm: 40, runsPerWeek: 4, level: 'overload', now: 0 });
    expect(d.basis.targetKm).toBe(36);
    expect(d.days.filter((x) => x.kind === 'run' || x.kind === 'long')).toHaveLength(3);
    const l = buildWeekPlan({ week: W, avgWeeklyKm: 10, runsPerWeek: 3, level: 'low', now: 0 });
    expect(l.days.filter((x) => x.kind === 'run' || x.kind === 'long')).toHaveLength(4);
    const novato = buildWeekPlan({ week: W, avgWeeklyKm: 0, runsPerWeek: 0, level: 'building', now: 0 });
    expect(novato.basis.targetKm).toBe(10);
    expect(novato.days.filter((x) => x.kind === 'run' || x.kind === 'long')).toHaveLength(3);
  });
  it('estado de cada día contra lo hecho', () => {
    const run = { day: '2026-12-15', kind: 'run' as const, km: 6 };
    expect(planStatus(run, { ...none, km: 5 }, '2026-12-17')).toBe('done'); // ≥ 80 %
    expect(planStatus(run, { ...none, km: 2 }, '2026-12-17')).toBe('partial');
    expect(planStatus(run, { ...none, strength: true }, '2026-12-17')).toBe('swapped');
    expect(planStatus(run, none, '2026-12-17')).toBe('missed');
    expect(planStatus(run, none, '2026-12-15')).toBe('today');
    expect(planStatus(run, none, '2026-12-14')).toBe('upcoming');
    const rest = { day: '2026-12-16', kind: 'activeRest' as const };
    expect(planStatus(rest, { ...none, km: 3 }, '2026-12-17')).toBe('done'); // hizo más: cumple
    expect(planStatus({ day: '2026-12-19', kind: 'hiit' }, { ...none, hiitMin: 12 }, '2026-12-19')).toBe('done');
  });
  it('lo guardado roto no se usa', () => {
    const p = buildWeekPlan({ week: W, avgWeeklyKm: 20, runsPerWeek: 3, level: 'ok', now: 1 });
    expect(parseWeekPlan(JSON.parse(JSON.stringify(p)))).toEqual(p);
    expect(parseWeekPlan({ ...p, days: p.days.slice(0, 6) })).toBeNull();
    expect(parseWeekPlan({ ...p, days: p.days.map((d, i) => (i === 2 ? { ...d, kind: 'yoga' } : d)) })).toBeNull();
  });
});

describe('plan armado a mitad de semana', () => {
  it('lo anterior a su creación no cuenta como fallado', () => {
    const run = { day: '2026-12-15', kind: 'run' as const, km: 6 };
    expect(planStatus(run, none, '2026-12-18', '2026-12-17')).toBe('before');
    expect(planStatus(run, { ...none, km: 6 }, '2026-12-18', '2026-12-17')).toBe('done');
    expect(planStatus({ ...run, day: '2026-12-17' }, none, '2026-12-18', '2026-12-17')).toBe('missed');
  });

  it('reprograma un día fallado a lo menos importante que quede, con interés', () => {
    const p = buildWeekPlan({ week: W, avgWeeklyKm: 20, runsPerWeek: 3, level: 'ok', now: 0 });
    // strength, run, activeRest, run, strength, hiit, long — hoy jueves 17
    const r = reschedule(p, '2026-12-15', '2026-12-17', new Set());
    expect(r.ok).toBe(true);
    if (!r.ok || 'folded' in r) throw new Error('x');
    expect(r.to).toBe('2026-12-19'); // pisa el HIIT del sábado, no el fondo ni la carrera de hoy
    expect(r.replaced).toBe('hiit');
    expect(r.km).toBe(8.5); // 7.5 × 1.1 → 8.25 → 8.5
    expect(r.plan.days[1]).toMatchObject({ movedTo: '2026-12-19' });
    expect(r.plan.days[5]).toMatchObject({ kind: 'run', km: 8.5, movedFrom: '2026-12-15' });
    expect(planStatus(r.plan.days[1]!, none, '2026-12-17')).toBe('moved');
    // no se mueve dos veces, ni un día por venir
    expect(reschedule(r.plan, '2026-12-15', '2026-12-17', new Set()).ok).toBe(false);
    expect(reschedule(p, '2026-12-18', '2026-12-17', new Set()).ok).toBe(false);
    // la fuerza fallada del lunes no pisa carreras ni fuerza
    const f = reschedule(r.plan, '2026-12-14', '2026-12-17', new Set());
    expect(f.ok).toBe(false); // ya no queda nada menos importante después de hoy y no tiene km para el fondo
  });
  it('sin lugar: la mitad de la carrera fallada se suma al fondo', () => {
    const p = buildWeekPlan({ week: W, avgWeeklyKm: 20, runsPerWeek: 3, level: 'ok', now: 0 });
    // hoy sábado ya hecho el HIIT: sólo queda el fondo
    const r = reschedule(p, '2026-12-17', '2026-12-19', new Set(['2026-12-19']));
    expect(r.ok && 'folded' in r).toBe(true);
    if (!r.ok || !('folded' in r)) throw new Error('x');
    expect(r.km).toBe(4); // 7.5 / 2 → 3.75 → 4
    expect(r.plan.days[6]?.km).toBe(12);
    expect(r.plan.days[3]?.movedTo).toBe('2026-12-20');
    // el fondo fallado sin lugar se pierde
    expect(reschedule(r.plan, '2026-12-14', '2026-12-20', new Set(['2026-12-20'])).ok).toBe(false);
  });
});
