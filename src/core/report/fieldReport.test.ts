import { describe, expect, it } from 'vitest';
import type { DayVerdict } from '@/core/discipline/verdict';
import { fieldReport, reportText, RISK_HOUR, type ReportInput } from './fieldReport';

const verdict = (o: Partial<DayVerdict> = {}): DayVerdict => ({
  day: '2026-12-17', status: 'ok', logged: true, deficitOk: true, trained: true, eaten: 1600, limit: 1900, burned: 400, kmRun: 5.2, penaltyKm: 0, reasons: [], ...o,
});
const input = (o: Partial<ReportInput> = {}): ReportInput => ({
  verdict: verdict(), closed: false, hour: 12, missionDay: 12, waterMl: 3250, waterGoalMl: 3250, sleepH: 7.5, steps: null, runs: 1, strengthEq: 0, workoutMin: 0, kgToday: 88.4, kgPrev: 88.7, bodyKg: 88.4, streak: 4, ...o,
});
const line = (r: ReturnType<typeof fieldReport>, id: string) => r.lines.find((l) => l.id === id);

describe('reporte de campo', () => {
  it('día completo en curso: cumplido, sin órdenes, 5/5', () => {
    const r = fieldReport(input());
    expect(r.status).toBe('ok');
    expect(r.title).toBe('Día 12 · en curso');
    expect(r.pending).toEqual([]);
    expect(r.score).toEqual({ done: 5, total: 5 });
    expect(line(r, 'food')).toMatchObject({ value: '1.600 / 2.300 kcal', tone: 'ok' });
    expect(line(r, 'margin')).toMatchObject({ label: 'Margen', value: '700 kcal', tone: 'ok' });
    expect(line(r, 'run')).toMatchObject({ value: '5,20 km', tone: 'ok' });
    expect(line(r, 'weight')).toMatchObject({ value: '88,4 kg (−0,3)', tone: 'ok' });
  });

  it('en curso con faltantes: órdenes concretas, y de noche pasa a zona roja', () => {
    const v = verdict({ logged: false, trained: false, deficitOk: false, eaten: 0, kmRun: 0, burned: 0, status: 'fail', reasons: ['noLog', 'noTrain'], penaltyKm: 8 });
    const base = { verdict: v, waterMl: 1000, sleepH: null, kgToday: null, runs: 0 };
    const r = fieldReport(input(base));
    expect(r.status).toBe('open');
    expect(r.pending).toEqual([
      'Cargá todo lo que comiste',
      'Entrená: 1 km, 100 reps, 10 min de rutina o 10.000 pasos',
      'Tomá 2,25 L más de agua',
      'Cargá cuántas horas dormiste',
      'Registrá el pesaje',
    ]);
    expect(r.headline).toBe('Misión en curso: 5 órdenes pendientes.');
    expect(line(r, 'food')).toMatchObject({ value: 'Sin cargar', tone: 'dim' });
    expect(line(r, 'margin')).toBeUndefined();
    const late = fieldReport(input({ ...base, hour: RISK_HOUR }));
    expect(late.status).toBe('risk');
    expect(late.headline).toBe('Zona roja: no registraste comida y no entrenaste. Quedan horas, no excusas.');
  });

  it('exceso en curso: zona roja con los km para quemarlo', () => {
    const v = verdict({ eaten: 2500, status: 'fail', deficitOk: false, reasons: ['over'], penaltyKm: 2.2 });
    const r = fieldReport(input({ verdict: v }));
    expect(r.status).toBe('risk');
    expect(r.headline).toContain('200 kcal de exceso');
    expect(r.pending[0]).toBe('Quemá el exceso: ~2,2 km');
    expect(line(r, 'margin')).toMatchObject({ label: 'Exceso', value: '200 kcal', tone: 'alert' });
    expect(r.score.done).toBe(4);
  });

  it('día cerrado: perdido con la deuda, o cumplido; sin órdenes', () => {
    const v = verdict({ trained: false, kmRun: 0, status: 'fail', reasons: ['noTrain'], penaltyKm: 3 });
    const r = fieldReport(input({ verdict: v, closed: true, kgToday: null }));
    expect(r.status).toBe('fail');
    expect(r.title).toBe('Día 12 · cerrado');
    expect(r.headline).toBe('Día perdido: no entrenaste. Deuda: +3,0 km.');
    expect(r.pending).toEqual([]);
    expect(fieldReport(input({ closed: true })).headline).toBe('Día cumplido. Así se hace.');
  });

  it('sin biometría: sin datos, sin ingesta', () => {
    const r = fieldReport(input({ verdict: verdict({ status: 'void', limit: 0 }) }));
    expect(r.status).toBe('void');
    expect(line(r, 'food')).toBeUndefined();
    expect(r.pending).toEqual([]);
  });

  it('texto plano para copiar', () => {
    const t = reportText(fieldReport(input()), '17/12', 4);
    expect(t.split('\n').slice(0, 3)).toEqual(['DEFICIT//OS · REPORTE DE CAMPO', 'DÍA 12 · EN CURSO · 17/12', 'Objetivos del día cumplidos. No regales lo ganado.']);
    expect(t).toContain('Ingesta: 1.600 / 2.300 kcal');
    expect(t).toContain('Objetivos: 5/5 · Racha: 4 d');
  });
});
