import { describe, expect, it } from 'vitest';
import { badgeText, groupInbox, unreadOf, type InboxEntry } from './inbox';

const at = (d: string, h: number): number => new Date(`${d}T${String(h).padStart(2, '0')}:00:00`).getTime();
const e = (ts: number, tone: InboxEntry['tone'] = 'ok', read = false): InboxEntry => ({ ts, tone, title: 't' + ts, read });

describe('inbox', () => {
  it('agrupa por día con etiquetas Hoy / Ayer / fecha, más nuevo primero', () => {
    const g = groupInbox([e(at('2026-03-08', 9)), e(at('2026-03-10', 8)), e(at('2026-03-10', 20)), e(at('2026-03-09', 12))], '2026-03-10');
    expect(g.map((x) => x.label)).toEqual(['Hoy', 'Ayer', expect.stringMatching(/08/)]);
    expect(g[0]!.items.map((i) => i.ts)).toEqual([at('2026-03-10', 20), at('2026-03-10', 8)]);
  });
  it('vacía → sin grupos', () => expect(groupInbox([], '2026-03-10')).toEqual([]));
  it('cuenta no leídos y detecta alertas', () => {
    expect(unreadOf([e(1), e(2, 'alert', true), e(3, 'active')])).toEqual({ count: 2, alert: false });
    expect(unreadOf([e(1, 'alert')])).toEqual({ count: 1, alert: true });
  });
  it('badge con tope', () => {
    expect(badgeText(3)).toBe('3');
    expect(badgeText(12)).toBe('9+');
  });
});
