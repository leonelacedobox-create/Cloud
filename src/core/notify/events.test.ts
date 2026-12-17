import { describe, expect, it } from 'vitest';
import { diffEvents, shouldPop, type EventSnapshot } from './events';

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

describe('aviso de predicción', async () => {
  const { diffEvents } = await import('./events');
  const base = { rankIndex: 1, rankName: 'Soldado', streak: 2, week: '2026-12-14', challengesDone: [], closedDay: '2026-12-15', closedStatus: 'ok' as const, closedReasons: [], closedPenaltyKm: 0, debtKm: 0, accomplished: false };
  it('en fecha → tarde avisa con la fecha; vuelta avisa ok; sin campo (foto vieja) no avisa', () => {
    expect(diffEvents({ ...base, predLate: false }, { ...base, predLate: true, predDate: '2027-03-02' }).map((e) => [e.title, e.body])).toEqual([['Vas tarde', 'Al ritmo de 7 días llegás el 02/03/2027, después del límite.']]);
    expect(diffEvents({ ...base, predLate: true }, { ...base, predLate: false, predDate: '2027-01-20' })[0]!.title).toBe('De vuelta en fecha');
    expect(diffEvents(base, { ...base, predLate: true })).toEqual([]);
  });
});

describe('respaldo vencido', () => {
  it('avisa una vez por semana vencida, nunca al ponerse al día', () => {
    expect(diffEvents(base, { ...base, backupWeeks: 0 })).toEqual([]);
    expect(diffEvents({ ...base, backupWeeks: 0 }, { ...base, backupWeeks: 1, backupNever: true })[0]).toMatchObject({ tone: 'alert', title: 'Respaldo vencido', body: expect.stringContaining('7+ días de misión sin un solo respaldo'), key: 'backup' });
    expect(diffEvents({ ...base, backupWeeks: 1 }, { ...base, backupWeeks: 1 })).toEqual([]);
    expect(diffEvents({ ...base, backupWeeks: 1 }, { ...base, backupWeeks: 2, backupNever: false })[0]!.body).toContain('14+ días sin exportar');
    expect(diffEvents({ ...base, backupWeeks: 3 }, { ...base, backupWeeks: 0 })).toEqual([]);
  });
});

describe('almacenamiento', () => {
  it('avisa al subir de nivel, una vez; vuelve a avisar sólo si bajó y subió otra vez', () => {
    const at = (storageLevel?: EventSnapshot['storageLevel']) => ({ ...base, storageLevel });
    expect(diffEvents(at(), at('ok'))).toEqual([]);
    expect(diffEvents(at('ok'), at('warn'))).toEqual([expect.objectContaining({ tone: 'active', key: 'storage', title: 'Almacenamiento por encima del 60 %' })]);
    expect(diffEvents(at('warn'), at('warn'))).toEqual([]);
    expect(diffEvents(at('warn'), at('full'))[0]).toMatchObject({ tone: 'alert', title: 'Almacenamiento casi lleno', body: expect.stringContaining('compactá rutas viejas') });
    expect(diffEvents(at('full'), at('ok'))).toEqual([]);
    expect(diffEvents(at(), at('full'))[0]!.key).toBe('storage'); // foto vieja sin el campo: cuenta como ok
    expect(shouldPop({ tone: 'active', key: 'storage' }, true)).toBe(true);
  });
});

describe('logros en silencio', () => {
  it('los fallos y la misión cumplida saltan siempre; los logros menores, según la preferencia', () => {
    expect(shouldPop({ tone: 'alert', key: 'closed' }, true)).toBe(true);
    expect(shouldPop({ tone: 'alert', key: 'rank' }, true)).toBe(true);
    expect(shouldPop({ tone: 'ok', key: 'mission' }, true)).toBe(true);
    expect(shouldPop({ tone: 'ok', key: 'rank' }, true)).toBe(false);
    expect(shouldPop({ tone: 'ok' }, true)).toBe(false);
    expect(shouldPop({ tone: 'ok', key: 'streak' }, false)).toBe(true);
  });
});
