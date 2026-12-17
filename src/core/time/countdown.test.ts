import { describe, expect, it } from 'vitest';
import { countdown } from './countdown';

describe('countdown', () => {
  it('descompone en días/horas/minutos/segundos', () => {
    const now = new Date('2026-12-17T10:00:00Z');
    const t = new Date('2026-12-19T13:04:05Z');
    expect(countdown(t, now)).toMatchObject({ days: 2, hours: 3, minutes: 4, seconds: 5, expired: false });
  });
  it('vencido queda en cero', () => {
    const c = countdown(new Date(0), new Date(1000));
    expect(c).toMatchObject({ days: 0, hours: 0, minutes: 0, seconds: 0, expired: true });
    expect(c.totalMs).toBe(-1000);
  });
});
