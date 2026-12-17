import { describe, expect, it } from 'vitest';
import { drainPerHour, minutesLeft } from './battery';

const s = (min: number, level: number, charging = false) => ({ t: min * 60_000, level, charging });

describe('batería en carrera', () => {
  it('consumo por hora sin contar la carga', () => {
    expect(drainPerHour([s(0, 80), s(30, 74)])).toBe(12);
    expect(drainPerHour([s(0, 80), s(10, 90, true), s(60, 70)])).toBe(10);
    expect(drainPerHour([s(0, 80), s(3, 79)])).toBeNull();
    expect(drainPerHour([s(0, 80)])).toBeNull();
  });
  it('minutos que quedan con reserva del 5 %', () => {
    expect(minutesLeft(29, 12)).toBe(120);
    expect(minutesLeft(4, 12)).toBe(0);
    expect(minutesLeft(50, null)).toBeNull();
  });
});
