import { describe, expect, it } from 'vitest';
import { addDays } from '@/core/time/dates';
import { activeMg, bedTs, cafLevel, cleanStimDays, cutoffTs, dayMg, doseWarning, parseDose, type Dose } from './caffeine';

const at = (s: string) => new Date(s).getTime();
const dose = (ts: string, mg: number, stim = false): Dose => ({ id: ts + mg, ts: at(ts), date: ts.slice(0, 10), mg, label: 'x', ...(stim ? { stim: true } : {}) });

describe('cafeína', () => {
  it('decae a la mitad cada 5 h', () => {
    const l = [dose('2026-12-17T08:00:00', 200)];
    expect(activeMg(l, at('2026-12-17T08:00:00'))).toBe(200);
    expect(activeMg(l, at('2026-12-17T13:00:00'))).toBe(100);
    expect(activeMg(l, at('2026-12-17T23:00:00'))).toBe(25);
    expect(activeMg(l, at('2026-12-17T07:00:00'))).toBe(0); // antes de tomarla
  });

  it('hora de cama y límite para el último café', () => {
    expect(new Date(bedTs('2026-12-17', '23:00')).getHours()).toBe(23);
    expect(new Date(bedTs('2026-12-17', '00:30')).getDate()).toBe(18); // de madrugada: día siguiente
    expect(new Date(cutoffTs('2026-12-17', '23:00', 100)).getHours()).toBe(18); // 100 → 50 mg en 5 h
    expect(new Date(cutoffTs('2026-12-17', '23:00', 200)).getHours()).toBe(13); // 200 → 50 en 10 h
  });

  it('totales, nivel y avisos', () => {
    const l = [dose('2026-12-17T08:00:00', 130), dose('2026-12-17T11:00:00', 95), dose('2026-12-16T20:00:00', 65)];
    expect(dayMg(l, '2026-12-17')).toBe(225);
    expect(cafLevel(0)).toBe('none');
    expect(cafLevel(320)).toBe('high');
    expect(cafLevel(450)).toBe('over');
    expect(doseWarning({ mg: 200, ts: 0, dayTotalBefore: 250, bedMg: 0, afterCutoff: false })).toMatch(/450 mg hoy/);
    expect(doseWarning({ mg: 300, ts: 0, dayTotalBefore: 0, bedMg: 0, afterCutoff: false })).toMatch(/taquicardia/);
    expect(doseWarning({ mg: 95, ts: 0, dayTotalBefore: 0, bedMg: 60, afterCutoff: true })).toMatch(/60 mg encima/);
    expect(doseWarning({ mg: 95, ts: 0, dayTotalBefore: 0, bedMg: 20, afterCutoff: false })).toBeNull();
  });

  it('días sin estimulantes desde que se registra', () => {
    const l = [dose('2026-12-10T08:00:00', 95), dose('2026-12-12T17:00:00', 200, true), dose('2026-12-16T08:00:00', 95)];
    expect(cleanStimDays(l, '2026-12-17', addDays)).toBe(4); // 13 a 16
    expect(cleanStimDays([dose('2026-12-14T08:00:00', 95)], '2026-12-17', addDays)).toBe(3);
    expect(cleanStimDays([], '2026-12-17', addDays)).toBe(0);
  });

  it('lo guardado roto no entra', () => {
    expect(parseDose({ id: 'a', ts: 1, date: '2026-12-17', mg: 95, label: 'Café' })).toMatchObject({ mg: 95 });
    expect(parseDose({ id: 'a', ts: 1, date: '2026-12-17', mg: 5000 })).toBeNull();
    expect(parseDose({ id: 'a', ts: 1, date: 'ayer', mg: 95 })).toBeNull();
    expect(parseDose({ id: 'a', ts: 1, date: '2026-12-17', mg: 95, stim: true })!.stim).toBe(true);
  });
});
