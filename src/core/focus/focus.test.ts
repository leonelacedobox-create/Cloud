import { describe, expect, it } from 'vitest';
import { appendLog, closeSession, fmtClock, focusProgress, focusStats, FOCUS_LOG_MAX, parseLog, parseSession, type FocusEntry, type FocusSession } from './focus';

const t0 = new Date(2026, 11, 17, 10, 0).getTime();
const s: FocusSession = { startedAt: t0, minutes: 25, leaves: 1, muted: 2 };

describe('modo enfoque', () => {
  it('reloj y progreso del bloque', () => {
    expect(focusProgress(s, t0 + 60_000)).toMatchObject({ remainingMs: 24 * 60_000, done: false });
    expect(focusProgress(s, t0 - 5000).elapsedMs).toBe(0);
    expect(focusProgress(s, t0 + 26 * 60_000)).toMatchObject({ remainingMs: 0, pct: 1, done: true });
    expect(fmtClock(25 * 60_000)).toBe('25:00');
    expect(fmtClock(59_001)).toBe('1:00');
    expect(fmtClock(90 * 60_000)).toBe('1:30:00');
    expect(fmtClock(-3)).toBe('0:00');
  });

  it('cierre: cumplido al llegar al final, abandonado antes (minutos hechos)', () => {
    expect(closeSession(s, t0 + 25 * 60_000)).toEqual({ date: '2026-12-17', ts: t0, min: 25, done: true, leaves: 1 });
    expect(closeSession(s, t0 + 12.5 * 60_000)).toMatchObject({ min: 12, done: false });
  });

  it('estadísticas de hoy y de la semana', () => {
    const e = (date: string, min: number, done: boolean): FocusEntry => ({ date, ts: 0, min, done, leaves: 0 });
    const log = [e('2026-12-01', 25, true), e('2026-12-11', 45, true), e('2026-12-16', 10, false), e('2026-12-17', 25, true), e('2026-12-17', 5, false)];
    expect(focusStats(log, '2026-12-17')).toEqual({ todayBlocks: 1, todayMin: 30, weekMin: 85, weekRate: 0.5 });
    expect(focusStats([], '2026-12-17').weekRate).toBeNull();
  });

  it('registro con tope y lectura tolerante', () => {
    let log: FocusEntry[] = [];
    for (let i = 0; i < FOCUS_LOG_MAX + 5; i++) log = appendLog(log, { date: '2026-12-17', ts: i, min: 1, done: true, leaves: 0 });
    expect(log).toHaveLength(FOCUS_LOG_MAX);
    expect(log[0]!.ts).toBe(5);
    expect(parseSession({ startedAt: t0, minutes: 30 })).toBeNull();
    expect(parseSession({ startedAt: t0, minutes: 45, leaves: -1 })).toEqual({ startedAt: t0, minutes: 45, leaves: 0, muted: 0 });
    expect(parseLog([{ date: '2026-12-17', ts: 1, min: 500, done: true }, { date: 'x' }, 3])).toEqual([{ date: '2026-12-17', ts: 1, min: 90, done: true, leaves: 0 }]);
  });
});
