import { describe, expect, it } from 'vitest';
import { computeStreak } from './streak';
import { evaluateDay, type DayFacts, type DayVerdict } from './verdict';

const facts = (p: Partial<DayFacts> = {}): DayFacts => ({
  day: '2026-12-10',
  eaten: 1500,
  foodEntries: 3,
  limit: 1800,
  burned: 0,
  kmRun: 5,
  minutesTrained: 30,
  strengthSessions: 0,
  stepsChecked: false,
  bodyKg: 90,
  ...p,
});

describe('veredicto del día', () => {
  it('cumple déficit + entrenamiento', () => {
    expect(evaluateDay(facts()).status).toBe('ok');
  });
  it('correr amplía el límite', () => {
    expect(evaluateDay(facts({ eaten: 2100, burned: 400 })).status).toBe('ok');
  });
  it('exceso → km de castigo redondeados hacia arriba', () => {
    const v = evaluateDay(facts({ eaten: 2000 })); // 200 kcal de más a 90 kg → 2.14 km → 2.2
    expect(v.status).toBe('fail');
    expect(v.reasons).toEqual(['over']);
    expect(v.penaltyKm).toBeCloseTo(2.2);
  });
  it('sin registro y sin entrenar', () => {
    const v = evaluateDay(facts({ foodEntries: 0, eaten: 0, kmRun: 0, minutesTrained: 0 }));
    expect(v.reasons).toEqual(['noLog', 'noTrain']);
    expect(v.penaltyKm).toBe(8);
  });
  it('pasos o fuerza cuentan como entrenamiento', () => {
    expect(evaluateDay(facts({ kmRun: 0, minutesTrained: 0, stepsChecked: true })).trained).toBe(true);
    expect(evaluateDay(facts({ kmRun: 0, minutesTrained: 0, strengthSessions: 1 })).trained).toBe(true);
  });
  it('sin biometría no se juzga', () => {
    expect(evaluateDay(facts({ limit: null })).status).toBe('void');
  });
});

const v = (day: string, status: DayVerdict['status']): DayVerdict => ({
  day,
  status,
  logged: true,
  deficitOk: status === 'ok',
  trained: status === 'ok',
  eaten: 0,
  limit: 0,
  burned: 0,
  kmRun: 0,
  penaltyKm: 0,
  reasons: [],
});
const ledger = (arr: [string, DayVerdict['status']][]) => Object.fromEntries(arr.map(([d, s]) => [d, v(d, s)]));

describe('racha', () => {
  it('cuenta días ok hasta ayer y suma hoy si ya cumplió', () => {
    const l = ledger([
      ['2026-12-10', 'ok'],
      ['2026-12-11', 'fail'],
      ['2026-12-12', 'ok'],
      ['2026-12-13', 'void'],
      ['2026-12-14', 'ok'],
    ]);
    expect(computeStreak(l, '2026-12-15', null, '2026-12-10')).toMatchObject({ current: 2, best: 2, broken: false });
    expect(computeStreak(l, '2026-12-15', v('2026-12-15', 'ok'), '2026-12-10')).toMatchObject({ current: 3, best: 3, todayDone: true });
  });
  it('ayer fallado → racha rota en 0', () => {
    const l = ledger([
      ['2026-12-12', 'ok'],
      ['2026-12-13', 'ok'],
      ['2026-12-14', 'fail'],
    ]);
    expect(computeStreak(l, '2026-12-15', null, '2026-12-12')).toEqual({ current: 0, best: 2, broken: true, todayDone: false });
  });
});
