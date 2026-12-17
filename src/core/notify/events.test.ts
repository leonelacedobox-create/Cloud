import { describe, expect, it } from 'vitest';
import { diffEvents, type EventSnapshot } from './events';

const base: EventSnapshot = {
  rankIndex: 2,
  rankName: 'Cabo',
  streak: 5,
  week: '2026-12-14',
  challengesDone: [],
  closedDay: '2026-12-15',
  closedStatus: 'ok',
  closedReasons: [],
  closedPenaltyKm: 0,
  debtKm: 3,
  accomplished: false,
};

describe('eventos', () => {
  it('sin foto previa no avisa', () => {
    expect(diffEvents(null, base)).toEqual([]);
    expect(diffEvents(base, base)).toEqual([]);
  });
  it('ascenso y degradación', () => {
    expect(diffEvents(base, { ...base, rankIndex: 3, rankName: 'Sargento' })[0]).toMatchObject({ tone: 'ok', title: 'Ascenso: Sargento' });
    expect(diffEvents(base, { ...base, rankIndex: 1, rankName: 'Soldado' })[0]).toMatchObject({ tone: 'alert', title: 'Degradado a Soldado' });
  });
  it('día cerrado fallado y racha', () => {
    const e = diffEvents(base, { ...base, closedDay: '2026-12-16', closedStatus: 'fail', closedReasons: ['No entrenaste'], closedPenaltyKm: 3, streak: 0 });
    expect(e).toEqual([{ tone: 'alert', title: 'Ayer fallaste', body: 'No entrenaste · +3.0 km de deuda', key: 'closed' }]);
    const ok = diffEvents(base, { ...base, closedDay: '2026-12-16', streak: 7 });
    expect(ok.map((x) => x.title)).toEqual(['Ayer: cumplido', 'Racha de 7 días']);
  });
  it('desafíos sólo en la misma semana', () => {
    expect(diffEvents(base, { ...base, challengesDone: ['Correr 20 km'] }).map((x) => x.body)).toEqual(['Correr 20 km']);
    expect(diffEvents(base, { ...base, week: '2026-12-21', challengesDone: ['Correr 20 km'] })).toEqual([]);
  });
  it('deuda saldada y misión cumplida', () => {
    expect(diffEvents(base, { ...base, debtKm: 0 }).map((x) => x.title)).toEqual(['Deuda saldada']);
    expect(diffEvents(base, { ...base, accomplished: true })[0]!.title).toBe('Misión cumplida');
  });
});
