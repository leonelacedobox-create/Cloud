import { beforeEach, describe, expect, it } from 'vitest';
import type { EventSnapshot } from '@/core/notify/events';
import { applySnapshot, eventsStore, markInboxRead } from './events';

const s: EventSnapshot = {
  rankIndex: 1,
  rankName: 'Soldado',
  streak: 2,
  week: '2026-12-14',
  challengesDone: [],
  closedDay: '2026-12-15',
  closedStatus: 'ok',
  closedReasons: [],
  closedPenaltyKm: 0,
  debtKm: 0,
  accomplished: false,
};

describe('bandeja de eventos', () => {
  beforeEach(() => eventsStore.reset());
  it('primera foto silenciosa, luego avisa y guarda en la bandeja', () => {
    expect(applySnapshot(s, 1)).toEqual([]);
    const e = applySnapshot({ ...s, rankIndex: 2, rankName: 'Cabo', streak: 3, closedDay: '2026-12-16' }, 2);
    expect(e.map((x) => x.title)).toEqual(['Ascenso: Cabo', 'Ayer: cumplido', 'Racha de 3 días']);
    const inbox = eventsStore.get().inbox;
    expect(inbox).toHaveLength(3);
    expect(inbox.every((i) => !i.read)).toBe(true);
    markInboxRead();
    expect(eventsStore.get().inbox.every((i) => i.read)).toBe(true);
    // misma foto: nada nuevo
    expect(applySnapshot(eventsStore.get().snap!, 3)).toEqual([]);
  });
});
