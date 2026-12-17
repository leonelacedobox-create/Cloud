import { beforeEach, describe, expect, it } from 'vitest';
import type { EventSnapshot } from '@/core/notify/events';
import { applySnapshot, clearInbox, eventsStore, INBOX_MAX, markInboxRead } from './events';
import { notify } from './notify';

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
  it('notify con log guarda en la bitácora; sin log no', () => {
    notify({ tone: 'ok', title: 'efímero', quiet: true, ms: 0 });
    notify({ tone: 'alert', title: 'Cediste', body: 'x', quiet: true, log: true, ms: 0 });
    const inbox = eventsStore.get().inbox;
    expect(inbox.map((i) => i.title)).toEqual(['Cediste']);
    expect(inbox[0]!.read).toBe(false);
  });
  it('tope de la bitácora y vaciado', () => {
    for (let i = 0; i < INBOX_MAX + 5; i++) notify({ tone: 'ok', title: 'c' + i, quiet: true, log: true, ms: 0 });
    const inbox = eventsStore.get().inbox;
    expect(inbox).toHaveLength(INBOX_MAX);
    expect(inbox[0]!.title).toBe('c' + (INBOX_MAX + 4));
    clearInbox();
    expect(eventsStore.get().inbox).toEqual([]);
  });
});
